using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using AlumniJobConnect.Services;
using Microsoft.Extensions.Configuration;
using AlumniJobConnect.Models;
using AlumniJobConnect.Features.Donations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;

namespace AlumniJobConnect.Areas.Admin.Controllers;

[Area("Admin"),Authorize(Roles="Admin")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class DonationsController : Controller
{
    private readonly AlumniJobConnectContext _db;
    private readonly DonationStore _store;
    private readonly IWebHostEnvironment _environment;
    private readonly EmailService _mail;
    private readonly ILogger<DonationsController> _logger;
    public DonationsController(AlumniJobConnectContext db, IConfiguration configuration,
        ILogger<DonationsController> logger, IWebHostEnvironment environment)
    {
        _db=db; _store=new(db); _environment=environment;
        _mail=new EmailService(configuration); _logger=logger;
    }
    private async Task<int?> AdminAsync()
    {
        if(!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id))return null;
        return await _db.Users.AnyAsync(u=>u.UserId==id && u.IsActive &&
            u.UserRoles.Any(r=>r.Role.RoleName=="Admin"))?id:null;
    }
    [HttpGet("/Admin/Donations",Name="AdminDonations")]
    public async Task<IActionResult> Index(int page=1)
    {
        if(!(await AdminAsync()).HasValue)return Forbid();
        page=Math.Clamp(page,1,10000);
        var rows=await _store.ListAsync(page);
        ViewBag.Page=page;ViewBag.HasMore=rows.Count>20;
        return View(rows.Take(20).ToList());
    }
    [HttpGet("/Admin/Donations/Create",Name="AdminDonationCreate")]
    public async Task<IActionResult> Create()
    {
        if(!(await AdminAsync()).HasValue)return Forbid();
        return View(new CampaignInput());
    }
    [HttpPost("/Admin/Donations/Create"),ValidateAntiForgeryToken]
    [RequestSizeLimit(3 * 1024 * 1024)]
    public async Task<IActionResult> Create(CampaignInput input, IFormFile? qrImage)
    {
        var admin=await AdminAsync();if(!admin.HasValue)return Forbid();
        input.Title=input.Title?.Trim()??"";
        input.Description=input.Description?.Trim()??"";
        input.BankName=input.BankName?.Trim()??"";
        input.AccountNumber=input.AccountNumber?.Trim()??"";
        input.AccountHolder=input.AccountHolder?.Trim()??"";
        // Đường dẫn chỉ được tạo từ file tải lên, không nhận từ trình duyệt.
        input.QrImagePath=null;
        ModelState.Remove(nameof(input.QrImagePath));
        if(input.StartsOn>input.EndsOn || input.StartsOn.Year<2000 || input.EndsOn.Year>2100)
            ModelState.AddModelError("EndsOn","Thời gian phải hợp lệ, từ năm 2000 đến 2100.");
        if(new[]{input.Title,input.Description,input.BankName,input.AccountNumber,input.AccountHolder}.Any(string.IsNullOrWhiteSpace))
            ModelState.AddModelError("","Vui lòng nhập đầy đủ thông tin bắt buộc.");
        if(input.TargetAmount.HasValue && input.TargetAmount!=decimal.Truncate(input.TargetAmount.Value))
            ModelState.AddModelError("TargetAmount","Mục tiêu phải là số tiền nguyên đồng.");
        string? extension=null;
        if(qrImage!=null)
        {
            if(qrImage.Length==0 || qrImage.Length>2*1024*1024)
                ModelState.AddModelError("qrImage","Chọn ảnh PNG hoặc JPG, dung lượng tối đa 2 MB.");
            else
            {
                extension=Path.GetExtension(qrImage.FileName).ToLowerInvariant();
                var header=new byte[8];
                await using var stream=qrImage.OpenReadStream();
                var count=await stream.ReadAtLeastAsync(header,header.Length,throwOnEndOfStream:false);
                var png=count==8 && header.SequenceEqual(new byte[]{137,80,78,71,13,10,26,10});
                var jpg=count>=3 && header[0]==255 && header[1]==216 && header[2]==255;
                if(!((extension==".png" && png) || ((extension==".jpg" || extension==".jpeg") && jpg)))
                    ModelState.AddModelError("qrImage","File phải là ảnh PNG hoặc JPG hợp lệ.");
            }
        }
        if(!ModelState.IsValid)return View(input);
        string? savedFile=null;
        try
        {
            if(qrImage!=null)
            {
                var folder=Path.Combine(_environment.WebRootPath,"images","donations");
                Directory.CreateDirectory(folder);
                var fileName=Guid.NewGuid().ToString("N")+extension;
                savedFile=Path.Combine(folder,fileName);
                await using(var file=new FileStream(savedFile,FileMode.CreateNew,FileAccess.Write))
                    await qrImage.CopyToAsync(file);
                input.QrImagePath="/images/donations/"+fileName;
            }
        await _db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO dbo.DonationCampaigns
        (Title,Description,StartsOn,EndsOn,TargetAmount,BankName,AccountNumber,AccountHolder,QrImagePath,CreatedByUserId)
        VALUES({input.Title},{input.Description},{input.StartsOn},{input.EndsOn},{input.TargetAmount},
          {input.BankName},{input.AccountNumber},{input.AccountHolder},{input.QrImagePath},{admin.Value})
        """);
        }
        catch(Exception ex)
        {
            if(savedFile!=null)
            {
                try { System.IO.File.Delete(savedFile); }
                catch(Exception cleanupError) { _logger.LogWarning("Không thể dọn ảnh QR: {Type}",cleanupError.GetType().Name); }
            }
            _logger.LogError("Không thể tạo đợt ủng hộ: {Type}",ex.GetType().Name);
            ModelState.AddModelError("","Chưa tạo được đợt ủng hộ. Vui lòng kiểm tra kết nối dữ liệu, quyền ghi thư mục ảnh và chọn lại ảnh.");
            return View(input);
        }
        TempData["DonationSuccess"]="Đã tạo đợt ủng hộ.";
        return RedirectToRoute("AdminDonations");
    }
    [HttpGet("/Admin/Donations/{id:int}",Name="AdminDonationDetails")]
    public async Task<IActionResult> Details(int id,int page=1)
    {
        if(!(await AdminAsync()).HasValue)return Forbid();
        var c=await _store.CampaignAsync(id);if(c==null)return NotFound();
        page=Math.Clamp(page,1,10000);
        var rows=await _store.ContributionsAsync(id,0,true,page);
        ViewBag.Campaign=c;ViewBag.Page=page;ViewBag.HasMore=rows.Count>20;
        return View(rows.Take(20).ToList());
    }
    [HttpPost("/Admin/Donations/{id:int}/Close",Name="AdminDonationClose"),ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(int id,int version,bool? closed)
    {
        if(!(await AdminAsync()).HasValue)return Forbid();
        if(!ModelState.IsValid || !closed.HasValue)return BadRequest();
        var n=await _db.Database.ExecuteSqlInterpolatedAsync($"""
        UPDATE dbo.DonationCampaigns SET IsClosed={closed.Value},Version=Version+1
        WHERE CampaignId={id} AND Version={version}
        """);
        TempData[n>0?"DonationSuccess":"DonationError"]=n>0?
            "Đã cập nhật. Khi bỏ đóng, đợt chỉ nhận đăng ký trong thời gian đã đặt.":
            "Dữ liệu đã thay đổi, vui lòng tải lại.";
        return RedirectToRoute("AdminDonationDetails",new{id});
    }
    [HttpPost("/Admin/Donations/{id:int}/Review",Name="AdminDonationReview"),ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(int id,int version,bool? confirmed,
        string? bankTransactionId,string? adminNote)
    {
        var admin=await AdminAsync();if(!admin.HasValue)return Forbid();
        if(!ModelState.IsValid || !confirmed.HasValue)return BadRequest();
        bankTransactionId=bankTransactionId?.Trim().ToUpperInvariant();
        adminNote=adminNote?.Trim();
        if((bankTransactionId?.Length??0)>100 || (adminNote?.Length??0)>1000 ||
            (confirmed.Value && string.IsNullOrWhiteSpace(bankTransactionId)) ||
            (!confirmed.Value && string.IsNullOrWhiteSpace(adminNote)))
        {
            TempData["DonationError"]="Xác nhận cần mã giao dịch ngân hàng (tối đa 100 ký tự); từ chối cần lý do (tối đa 1.000 ký tự).";
            return RedirectToRoute("AdminDonations");
        }
        var state=confirmed.Value?"Confirmed":"Rejected";
        if(!confirmed.Value)bankTransactionId=null;
        try
        {
            var n=await _db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE dbo.Donations SET State={state},BankTransactionId={bankTransactionId},
              AdminNote={adminNote},HandledByUserId={admin.Value},
              HandledAt=DATEADD(hour,7,SYSUTCDATETIME()),Version=Version+1
            WHERE DonationId={id} AND Version={version} AND State=N'Pending'
            """);
            TempData[n>0?"DonationSuccess":"DonationError"]=n>0?
                "Đã xử lý khoản đóng góp. Tổng tiền chỉ tính khoản đã nhận.":
                "Khoản đóng góp đã được xử lý hoặc đã thay đổi.";
            if(n>0 && confirmed.Value) await ThankDonorAsync(id);
        }
        catch(SqlException ex) when(ex.Number is 2601 or 2627)
        {
            TempData["DonationError"]="Mã giao dịch ngân hàng đã được sử dụng. Hãy đối chiếu lại, không xác nhận trùng.";
        }
        // Lịch sử chỉ hiển thị cho chủ khoản đóng góp và Admin.
        return RedirectToRoute("AdminDonations");
    }
    private async Task ThankDonorAsync(int id)
    {
        try
        {
            var receipt=await _db.Database.SqlQuery<DonationReceipt>($"""
                SELECT u.UserId,u.FullName,u.Email,d.Amount,d.TransferCode,c.Title
                FROM dbo.Donations d JOIN dbo.Users u ON u.UserId=d.UserId
                JOIN dbo.DonationCampaigns c ON c.CampaignId=d.CampaignId
                WHERE d.DonationId={id} AND d.State=N'Confirmed' AND u.IsActive=1
                """).SingleOrDefaultAsync();
            if(receipt==null)return;
            try
            {
                _db.Notifications.Add(new Notification {
                    UserId=receipt.UserId, Title="Đã xác nhận đóng góp",
                    Message="Đã nhận "+DonationLabels.Money(receipt.Amount)+" cho đợt: "+receipt.Title,
                    NotificationType="DONATION",
                    RelatedUrl=Url.RouteUrl("DonationPayment",new{id}),
                    IsRead=false,CreatedAt=DateTime.UtcNow.AddHours(7)
                });
                await _db.SaveChangesAsync();
            }
            catch(Exception notificationError)
            {
                _logger.LogWarning("Đã xác nhận đóng góp nhưng không lưu được thông báo. Loại lỗi: {Type}",
                    notificationError.GetType().Name);
            }
            if(!string.IsNullOrWhiteSpace(receipt.Email))
                await _mail.SendAsync(receipt.Email.Trim(),
                    "VinhUni Connect – Cảm ơn bạn đã đóng góp",
                    $"Xin chào {receipt.FullName},\n\n" +
                    $"Khoa đã xác nhận nhận được {DonationLabels.Money(receipt.Amount)} " +
                    $"cho đợt: {receipt.Title}.\n" +
                    $"Mã đóng góp: {receipt.TransferCode}\n\n" +
                    "Cảm ơn bạn đã đồng hành. Bạn có thể xem kết quả trong Lịch sử đóng góp trên VinhUni Connect.");
        }
        catch(Exception emailError)
        {
            _logger.LogWarning("Khoản đóng góp đã xác nhận; gửi thư cảm ơn thất bại. Loại lỗi: {Type}",
                emailError.GetType().Name);
        }
    }

}
