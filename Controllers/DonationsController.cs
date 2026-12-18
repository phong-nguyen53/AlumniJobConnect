using System.Security.Claims;
using AlumniJobConnect.Models;
using AlumniJobConnect.Features.Donations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AlumniJobConnect.Controllers;

[ResponseCache(NoStore=true, Location=ResponseCacheLocation.None)]
public class DonationsController : Controller
{
    private readonly AlumniJobConnectContext _db;
    private readonly DonationStore _store;
    public DonationsController(AlumniJobConnectContext db) { _db=db; _store=new(db); }

    private async Task<int?> DonorAsync()
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)) return null;
        return await _db.Users.AnyAsync(u=>u.UserId==id && u.IsActive &&
            u.UserRoles.Any(r=>r.Role.RoleName=="Alumni" || r.Role.RoleName=="Employer")) ? id : null;
    }
    [HttpGet("/Donations",Name="DonationList")]
    [AllowAnonymous]
    public async Task<IActionResult> Index(int page=1)
    {
        page=Math.Clamp(page,1,10000);
        var rows=await _store.ListAsync(page);
        ViewBag.Page=page; ViewBag.HasMore=rows.Count>20;
        return View(rows.Take(20).ToList());
    }
    [HttpGet("/Donations/{id:int}",Name="DonationDetails")]
    [AllowAnonymous]
    public async Task<IActionResult> Details(int id)
    {
        var c=await _store.CampaignAsync(id); if(c==null) return NotFound();
        return View(new CampaignPage { Campaign=c,Input=new() { CampaignId=id } });
    }
    [HttpPost("/Donations/Pledge",Name="DonationPledge")]
    [Authorize(Roles="Alumni,Employer"),ValidateAntiForgeryToken]
    public async Task<IActionResult> Pledge(DonationInput input)
    {
        var uid=await DonorAsync(); if(!uid.HasValue) return Forbid();
        var c=await _store.CampaignAsync(input.CampaignId); if(c==null) return NotFound();
        if(!c.IsOpen) ModelState.AddModelError("","Đợt chưa mở hoặc đã ngừng nhận đăng ký.");
        if(input.Amount!=decimal.Truncate(input.Amount))
            ModelState.AddModelError("Amount","Nhập số tiền nguyên đồng.");
        if(input.RequestId==Guid.Empty) ModelState.AddModelError("","Mã yêu cầu không hợp lệ.");
        if(!ModelState.IsValid) return View("Details",new CampaignPage {Campaign=c,Input=input});

        var code="VU"+input.RequestId.ToString("N").ToUpperInvariant();
        var today=DonationLabels.Today;
        // Khóa đợt trong lúc tạo khoản đóng góp để tránh đóng đợt đồng thời.
        await using var tx=await _db.Database.BeginTransactionAsync();
        await _db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO dbo.Donations(CampaignId,UserId,Amount,TransferCode,Note)
        SELECT c.CampaignId,{uid.Value},{input.Amount},{code},{input.Note}
        FROM dbo.DonationCampaigns c WITH(UPDLOCK,HOLDLOCK)
        WHERE c.CampaignId={input.CampaignId} AND c.IsClosed=0
          AND c.StartsOn<={today} AND c.EndsOn>={today}
          AND NOT EXISTS (SELECT 1 FROM dbo.Donations WITH(UPDLOCK,HOLDLOCK)
                           WHERE TransferCode={code})
        """);
        var found=await _db.Database.SqlQuery<int>($"""
        SELECT DonationId AS Value FROM dbo.Donations
        WHERE TransferCode={code} AND UserId={uid.Value} AND CampaignId={input.CampaignId}
        """).SingleOrDefaultAsync();
        await tx.CommitAsync();
        if(found==0) { TempData["DonationError"]="Đợt vừa đóng hoặc yêu cầu không hợp lệ."; return RedirectToRoute("DonationDetails",new{id=input.CampaignId}); }
        return RedirectToRoute("DonationPayment",new{id=found});
    }
    [HttpGet("/Donations/Payment/{id:int}",Name="DonationPayment")]
    [Authorize(Roles="Alumni,Employer")]
    public async Task<IActionResult> Payment(int id)
    {
        var uid=await DonorAsync(); if(!uid.HasValue) return Forbid();
        var d=await _store.DonationAsync(id,uid.Value); if(d==null)return NotFound();
        var c=await _store.CampaignAsync(d.CampaignId); if(c==null)return NotFound();
        return View(new PaymentPage { Campaign=c,Donation=d });
    }
    [HttpPost("/Donations/Transferred/{id:int}",Name="DonationTransferred")]
    [Authorize(Roles="Alumni,Employer"),ValidateAntiForgeryToken]
    public async Task<IActionResult> Transferred(int id,int version,string? transferReference)
    {
        var uid=await DonorAsync(); if(!uid.HasValue)return Forbid();
        transferReference=transferReference?.Trim();
        if((transferReference?.Length??0)>200) {TempData["DonationError"]="Mã giao dịch tối đa 200 ký tự.";return RedirectToRoute("DonationPayment",new{id});}
        // Vẫn cho báo đã chuyển sau khi đợt đóng để Admin đối chiếu tiền đã gửi.
        var n=await _db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE dbo.Donations SET State=N'Pending',TransferReference={transferReference},
          SubmittedAt=DATEADD(hour,7,SYSUTCDATETIME()),Version=Version+1
        WHERE DonationId={id} AND UserId={uid.Value}
          AND State=N'AwaitingTransfer' AND Version={version}
        """);
        TempData[n>0?"DonationSuccess":"DonationError"]=n>0?
            "Đã báo chuyển khoản. Vui lòng chờ Admin đối chiếu tiền thực nhận.":
            "Khoản đóng góp đã thay đổi. Vui lòng kiểm tra lại.";
        return RedirectToRoute("DonationPayment",new{id});
    }
    [HttpPost("/Donations/Cancel/{id:int}",Name="DonationCancel")]
    [Authorize(Roles="Alumni,Employer"),ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id,int version)
    {
        var uid=await DonorAsync(); if(!uid.HasValue)return Forbid();
        var n=await _db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE dbo.Donations SET State=N'Cancelled',Version=Version+1
        WHERE DonationId={id} AND UserId={uid.Value}
          AND State=N'AwaitingTransfer' AND Version={version}
        """);
        TempData[n>0?"DonationSuccess":"DonationError"]=n>0?
            "Đã hủy đăng ký đóng góp.":"Chỉ được hủy khoản chưa báo chuyển tiền.";
        return RedirectToRoute("DonationPayment",new{id});
    }
    [HttpGet("/Donations/My",Name="MyDonations")]
    [Authorize(Roles="Alumni,Employer")]
    public async Task<IActionResult> My(int page=1)
    {
        var uid=await DonorAsync(); if(!uid.HasValue)return Forbid();
        page=Math.Clamp(page,1,10000);
        var rows=await _store.ContributionsAsync(0,uid.Value,false,page);
        ViewBag.Page=page;ViewBag.HasMore=rows.Count>20;
        return View(rows.Take(20).ToList());
    }
}
