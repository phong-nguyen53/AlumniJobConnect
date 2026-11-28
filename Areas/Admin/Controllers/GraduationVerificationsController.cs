using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AlumniJobConnect.Models;
using AlumniJobConnect.Features.GraduationVerification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AlumniJobConnect.Areas.Admin.Controllers;
[Area("Admin")]
[Authorize(Roles = "Admin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class GraduationVerificationsController : Controller
{
    private readonly AlumniJobConnectContext _db;
    private readonly ILogger<GraduationVerificationsController> _logger;
    public GraduationVerificationsController(AlumniJobConnectContext db, ILogger<GraduationVerificationsController> logger) { _db = db; _logger = logger; }
    private int UserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : 0;
    [HttpGet("/Admin/GraduationVerifications")]
    public async Task<IActionResult> Index(string? state = "Pending", int page = 1)
    {
        if (!await GraduationData.HasRole(_db, UserId, "Admin")) return Forbid();
        if (state is not ("Pending" or "Approved" or "Rejected" or "Cancelled" or "Superseded")) state = "Pending";
        page = Math.Clamp(page, 1, 100000); ViewBag.State = state; ViewBag.Page = page;
        var rows = await GraduationData.Rows(_db).Where(r => r.State == state).OrderByDescending(r => r.RequestId).Skip((page - 1) * 20).Take(21).ToListAsync();
        ViewBag.HasMore = rows.Count > 20; return View(rows.Take(20).ToList());
    }
    [HttpPost("/Admin/GraduationVerifications/Review")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(int requestId, string? decision, string? adminNote)
    {
        var admin = UserId;
        if (!await GraduationData.HasRole(_db, admin, "Admin")) return Forbid();
        adminNote = adminNote?.Trim();
        if (!ModelState.IsValid || decision is not ("Approved" or "Rejected") || adminNote?.Length > 1000 || (decision == "Rejected" && string.IsNullOrWhiteSpace(adminNote)))
        {
            TempData["Error"] = "Chọn kết quả hợp lệ; khi từ chối cần nhập lý do tối đa 1.000 ký tự."; return RedirectToAction(nameof(Index));
        }
        try
        {
            await using var tx = await _db.Database.BeginTransactionAsync();
            // Khóa theo cùng thứ tự với Submit: hồ sơ trước, yêu cầu sau.
            var owner = await _db.Database.SqlQuery<int>($"""
    SELECT UserId AS [Value] FROM dbo.GraduationRequests WHERE RequestId={requestId}
    """).SingleOrDefaultAsync();
            if (owner == 0) return NotFound();
            if (owner == admin) { TempData["Error"] = "Không được tự duyệt hồ sơ của mình."; return RedirectToAction(nameof(Index)); }
            var alumni = await _db.Database.SqlQuery<int>($"""
    SELECT AlumniId AS [Value] FROM dbo.AlumniProfiles WITH(UPDLOCK,HOLDLOCK) WHERE UserId={owner}
    """).SingleOrDefaultAsync();
            if (alumni == 0 || !await GraduationData.HasRole(_db, owner, "Alumni"))
            {
                TempData["Error"] = "Hồ sơ hoặc tài khoản người gửi không còn hợp lệ."; return RedirectToAction(nameof(Index));
            }
            var changed = await _db.Database.ExecuteSqlInterpolatedAsync($"""
    UPDATE dbo.GraduationRequests SET State={decision},AdminNote={adminNote},ReviewedByUserId={admin},ReviewedAtUtc=SYSUTCDATETIME()
    WHERE RequestId={requestId} AND State='Pending';
    """);
            if (changed == 0) { TempData["Error"] = "Yêu cầu đã được xử lý. Hãy tải lại danh sách."; return RedirectToAction(nameof(Index)); }
            if (decision == "Approved") await _db.Database.ExecuteSqlInterpolatedAsync($"""
    UPDATE p SET GraduationYear=r.GraduationYear,IsGraduationVerified=1,
     GraduationConfirmedAtUtc=SYSUTCDATETIME(),ProfileUpdatedAt=SYSDATETIME()
    FROM dbo.AlumniProfiles p JOIN dbo.GraduationRequests r ON r.UserId=p.UserId WHERE r.RequestId={requestId};
    """);
            var message = decision == "Approved" ? "Hồ sơ tốt nghiệp của bạn đã được xác minh." : "Yêu cầu xác minh cần bổ sung. Lý do: " + adminNote;
            _db.Notifications.Add(new Notification
            {
                UserId = owner,
                Title = "Kết quả xác minh tốt nghiệp",
                Message = message,
                NotificationType = "Graduation",
                RelatedUrl = "/GraduationVerification",
                IsRead = false,
                CreatedAt = DateTime.Now
            });
            await _db.SaveChangesAsync(); await tx.CommitAsync(); TempData["Success"] = "Đã cập nhật kết quả và gửi thông báo.";
        }
        catch (Exception ex) { _logger.LogError(ex, "Không thể duyệt yêu cầu {RequestId}", requestId); TempData["Error"] = "Chưa lưu được kết quả. Vui lòng thử lại."; }
        return RedirectToAction(nameof(Index));
    }
}
