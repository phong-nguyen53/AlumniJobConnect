using AlumniJobConnect.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AlumniJobConnect.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class JobPostsController : Controller
{
    private readonly AlumniJobConnectContext _context;

    public JobPostsController(AlumniJobConnectContext context)
    {
        _context = context;
    }

    // Dùng cùng cách tính ngày với trang danh sách việc làm.
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);

    [HttpGet("/Admin/JobPosts", Name = "AdminJobPosts")]
    public async Task<IActionResult> Index()
    {
        var jobPosts = await _context.JobPosts
            .AsNoTracking()
            .Include(job => job.Company)
            .OrderByDescending(job => job.ApprovalStatus == "Pending")
            .ThenByDescending(job => job.CreatedAt)
            .ThenByDescending(job => job.JobPostId)
            .ToListAsync();

        return View(jobPosts);
    }

    [HttpPost("/Admin/JobPosts/{id:int}/Approve", Name = "AdminApproveJobPost")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id)
    {
        var today = Today;
        var now = DateTime.Now;

        var updated = await _context.JobPosts
            .Where(job => job.JobPostId == id && job.ApprovalStatus == "Pending")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.ApprovalStatus, "Approved")
                .SetProperty(job => job.IsPublished,
                    job => job.Deadline == null || job.Deadline >= today)
                .SetProperty(job => job.UpdatedAt, now));

        TempData[updated == 0 ? "JobPostError" : "JobPostSuccess"] =
            updated == 0
                ? "Tin không tồn tại hoặc đã được xử lý."
                : "Đã duyệt tin. Tin còn hạn được bật công khai; tin hết hạn vẫn được ẩn.";

        return RedirectToRoute("AdminJobPosts");
    }

    // Gửi trạng thái mong muốn, không đảo trạng thái mù khi gửi lại yêu cầu.
    [HttpPost("/Admin/JobPosts/{id:int}/SetPublished", Name = "AdminSetJobPostPublished")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPublished(int id, bool? published)
    {
        if (!ModelState.IsValid || !published.HasValue)
        {
            TempData["JobPostError"] = "Yêu cầu bật/tắt tin không hợp lệ.";
            return RedirectToRoute("AdminJobPosts");
        }

        var today = Today;
        var now = DateTime.Now;
        var desired = published.Value;

        var query = _context.JobPosts.Where(job => job.JobPostId == id);

        if (desired)
        {
            // Kiểm tra tại máy chủ kể cả khi người dùng tự sửa form.
            query = query.Where(job =>
                job.ApprovalStatus == "Approved" &&
                (job.Deadline == null || job.Deadline >= today));
        }

        var updated = await query.ExecuteUpdateAsync(setters => setters
            .SetProperty(job => job.IsPublished, desired)
            .SetProperty(job => job.UpdatedAt, now));

        TempData[updated == 0 ? "JobPostError" : "JobPostSuccess"] =
            updated == 0
                ? "Không thể thực hiện. Tin không tồn tại, chưa được duyệt hoặc đã hết hạn."
                : desired
                    ? "Đã bật công khai tin tuyển dụng."
                    : "Đã tắt công khai tin tuyển dụng.";

        return RedirectToRoute("AdminJobPosts");
    }

    [HttpGet("/Admin/JobPosts/{id:int}", Name = "AdminJobPostDetails")]
    public async Task<IActionResult> Details(int id)
    {
        var job = await _context.JobPosts
            .AsNoTracking()
            .Include(item => item.Company)
            .FirstOrDefaultAsync(item => item.JobPostId == id);

        if (job is null)
        {
            return NotFound();
        }

        return View(job);
    }

    [HttpPost("/Admin/JobPosts/{id:int}/Reject", Name = "AdminRejectJobPost")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(int id)
    {
        var now = DateTime.Now;

        var updated = await _context.JobPosts
            .Where(job => job.JobPostId == id && job.ApprovalStatus == "Pending")
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(job => job.ApprovalStatus, "Rejected")
                .SetProperty(job => job.IsPublished, false)
                .SetProperty(job => job.UpdatedAt, now));

        TempData[updated == 0 ? "JobPostError" : "JobPostSuccess"] =
            updated == 0
                ? "Tin không tồn tại hoặc đã được xử lý."
                : "Đã từ chối tin tuyển dụng.";

        return RedirectToRoute("AdminJobPosts");
    }
}
