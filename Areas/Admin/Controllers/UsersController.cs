using System.Linq;
using System.Threading.Tasks;
using AlumniJobConnect.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System;
using System.ComponentModel.DataAnnotations;

namespace AlumniJobConnect.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = "Admin")]
public class UsersController : Controller
{
    private readonly AlumniJobConnectContext _context;
    private readonly Microsoft.Extensions.Logging.ILogger<UsersController> _logger;

    public UsersController(AlumniJobConnectContext context,
        Microsoft.Extensions.Logging.ILogger<UsersController> logger)
    {
        _context = context;
        _logger = logger;
    }

    // GET /Admin/Users
    // GET /Admin/Users/Index
    [HttpGet("/Admin/Users", Name = "AdminUsers")]
    [HttpGet("/Admin/Users/Index")]
    public async Task<IActionResult> Index([FromQuery] string? role)
    {
        role = role?.Trim();

        IQueryable<User> query = _context.Users
            .AsNoTracking()
            .Include(user => user.UserRoles)
            .ThenInclude(userRole => userRole.Role);

        if (!string.IsNullOrWhiteSpace(role))
        {
            query = query.Where(user =>
                user.UserRoles.Any(userRole => userRole.Role.RoleName == role));
        }

        var users = await query
            .OrderBy(user => user.FullName)
            .ThenBy(user => user.UserId)
            .ToListAsync();

        ViewData["SelectedRole"] = role;
        return View(users);
    }
    public sealed class CreateUserInput
    {
        [Required(ErrorMessage = "Vui lòng nhập họ tên.")]
        public string FullName { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập email.")]
        [EmailAddress(ErrorMessage = "Email chưa đúng định dạng.")]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Vui lòng nhập mật khẩu.")]
        [StringLength(128, MinimumLength = 8,
            ErrorMessage = "Mật khẩu phải có từ 8 đến 128 ký tự.")]
        public string Password { get; set; } = "";

        [Compare(nameof(Password), ErrorMessage = "Hai mật khẩu không khớp.")]
        public string ConfirmPassword { get; set; } = "";

        public string? Phone { get; set; }

        public string RoleName { get; set; } = "Alumni";

        public string? CompanyName { get; set; }
    }

    [HttpGet("/Admin/Users/Create", Name = "AdminCreateUser")]
    public IActionResult Create()
    {
        return View(new CreateUserInput());
    }

    [HttpPost("/Admin/Users/Create", Name = "AdminCreateUserSubmit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateUserInput input)
    {
        input.FullName = input.FullName.Trim();
        input.Email = input.Email.Trim().ToLowerInvariant();
        input.CompanyName = input.CompanyName?.Trim();

        if (input.RoleName is not ("Admin" or "Alumni" or "Employer"))
        {
            ModelState.AddModelError(nameof(input.RoleName), "Vai trò không hợp lệ.");
        }

        if (input.RoleName == "Employer" && string.IsNullOrWhiteSpace(input.CompanyName))
        {
            ModelState.AddModelError(nameof(input.CompanyName),
                "Vui lòng nhập tên doanh nghiệp.");
        }

        if (!ModelState.IsValid)
        {
            return View(input);
        }

        try
        {
            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            if (await _context.Users.AnyAsync(user => user.Email.ToLower() == input.Email))
            {
                ModelState.AddModelError(nameof(input.Email), "Email này đã có tài khoản.");
                return View(input);
            }

            var role = await _context.Roles
                .SingleOrDefaultAsync(item => item.RoleName == input.RoleName);

            if (role is null)
            {
                ModelState.AddModelError(nameof(input.RoleName),
                    "Vai trò này chưa có trong cơ sở dữ liệu.");
                return View(input);
            }

            var now = DateTime.Now;

            var user = new User
            {
                FullName = input.FullName,
                Email = input.Email,
                Phone = input.Phone?.Trim(),
                IsActive = true,
                CreatedAt = now
            };

            user.PasswordHash = new Microsoft.AspNetCore.Identity.PasswordHasher<User>()
                .HashPassword(user, input.Password);

            user.UserRoles.Add(new UserRole
            {
                User = user,
                Role = role,
                AssignedAt = now
            });

            if (input.RoleName == "Alumni")
            {
                user.AlumniProfile = new AlumniProfile
                {
                    User = user,
                    ProfileUpdatedAt = now
                };
            }

            _context.Users.Add(user);

            if (input.RoleName == "Employer")
            {
                _context.Companies.Add(new Company
                {
                    User = user,
                    CompanyName = input.CompanyName!,
                    VerificationStatus = "Pending",
                    CreatedAt = now
                });
            }

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError("",
                "Chưa lưu được tài khoản. Vui lòng kiểm tra dữ liệu và thử lại.");
            return View(input);
        }

        return RedirectToRoute("AdminUsers");
    }
    [HttpGet("/Admin/Users/{id:int}/Edit", Name = "AdminEditUser")]
    public async Task<IActionResult> Edit([FromRoute] int id)
    {
        var user = await _context.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.UserId == id);

        if (user is null)
        {
            return NotFound();
        }

        return View(user);
    }

    [HttpPost("/Admin/Users/{id:int}/Edit", Name = "AdminEditUserSubmit")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        [FromRoute] int id,
        [FromForm] string? fullName,
        [FromForm] string? phone)
    {
        var user = await _context.Users.FindAsync(id);

        if (user is null)
        {
            return NotFound();
        }

        user.FullName = fullName?.Trim() ?? "";
        user.Phone = string.IsNullOrWhiteSpace(phone) ? null : phone.Trim();

        if (user.FullName.Length == 0)
        {
            ModelState.AddModelError(nameof(fullName), "Vui lòng nhập họ tên.");
        }

        if (!ModelState.IsValid)
        {
            return View(user);
        }

        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError("", "Chưa lưu được thay đổi. Vui lòng kiểm tra dữ liệu.");
            return View(user);
        }

        TempData["UserSuccess"] = "Đã cập nhật tài khoản.";
        return RedirectToRoute("AdminUsers");
    }
    [HttpPost("/Admin/Users/{id:int}/GrantAdmin", Name = "AdminGrantUserRole")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GrantAdmin(
    [FromRoute] int id,
    [FromForm] string? currentRole)
    {
        try
        {
            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var user = await _context.Users
                .Include(item => item.UserRoles)
                .FirstOrDefaultAsync(item => item.UserId == id);

            var adminRole = await _context.Roles
                .SingleOrDefaultAsync(role => role.RoleName == "Admin");

            if (user is null || !user.IsActive)
            {
                TempData["UserError"] = "Tài khoản không tồn tại hoặc đang bị tắt.";
            }
            else if (adminRole is null)
            {
                TempData["UserError"] = "Chưa có vai trò Admin trong cơ sở dữ liệu.";
            }
            else if (user.UserRoles.Any(link => link.RoleId == adminRole.RoleId))
            {
                TempData["UserSuccess"] = "Tài khoản này đã có quyền quản trị.";
            }
            else
            {
                user.UserRoles.Add(new UserRole
                {
                    User = user,
                    Role = adminRole,
                    AssignedAt = DateTime.Now
                });

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                TempData["UserSuccess"] =
                    $"Đã cấp quyền quản trị cho {user.Email}. Hãy đăng nhập lại để nhận quyền mới.";
            }
        }
        catch (DbUpdateException)
        {
            TempData["UserError"] = "Chưa cấp được quyền. Vui lòng thử lại.";
        }

        return RedirectToRoute("AdminUsers", new { role = currentRole });
    }
    [HttpPost("/Admin/Users/{id:int}/RevokeAdmin", Name = "AdminRevokeUserRole")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevokeAdmin([FromRoute] int id)
    {
        var currentUserId = User.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (!int.TryParse(currentUserId, out var adminId) || adminId == id)
        {
            TempData["UserError"] = "Bạn không thể gỡ quyền quản trị của chính mình.";
            return RedirectToRoute("AdminUsers");
        }

        try
        {
            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var canManageUsers = await _context.Users.AnyAsync(user =>
                user.UserId == adminId &&
                user.IsActive &&
                user.UserRoles.Any(link => link.Role.RoleName == "Admin"));

            if (!canManageUsers)
            {
                return Forbid();
            }

            var target = await _context.Users
                .Include(user => user.UserRoles)
                .ThenInclude(link => link.Role)
                .FirstOrDefaultAsync(user => user.UserId == id);

            var adminLink = target?.UserRoles
                .FirstOrDefault(link => link.Role.RoleName == "Admin");

            if (target is null || adminLink is null)
            {
                TempData["UserError"] = "Tài khoản không tồn tại hoặc đã được gỡ quyền quản trị.";
                return RedirectToRoute("AdminUsers");
            }

            if (!target.UserRoles.Any(link => link.Role.RoleName != "Admin"))
            {
                TempData["UserError"] = "Tài khoản này chỉ có vai trò Quản trị viên.";
                return RedirectToRoute("AdminUsers");
            }

            _context.Remove(adminLink);
            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["UserSuccess"] = "Đã gỡ quyền quản trị và giữ các vai trò còn lại.";
        }
        catch (DbUpdateException)
        {
            TempData["UserError"] = "Chưa gỡ được quyền quản trị. Vui lòng thử lại.";
        }

        return RedirectToRoute("AdminUsers");
    }
    // Xóa vĩnh viễn tài khoản và dữ liệu nghiệp vụ liên quan.
    [HttpPost("/Admin/Users/{id:int}/Delete", Name = "AdminDeleteUser")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete([FromRoute] int id)
    {
        var claim = User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (!int.TryParse(claim, out var currentUserId))
            return Forbid();

        try
        {
            await using var transaction = await _context.Database
                .BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

            var canDelete = await _context.Users.AnyAsync(user =>
                user.UserId == currentUserId && user.IsActive &&
                user.UserRoles.Any(link => link.Role.RoleName == "Admin"));
            if (!canDelete)
                return Forbid();

            if (id == currentUserId)
            {
                TempData["UserError"] = "Bạn không thể xóa tài khoản đang đăng nhập.";
                return RedirectToRoute("AdminUsers");
            }

            var target = await _context.Users.AsNoTracking()
                .Where(user => user.UserId == id)
                .Select(user => new
                {
                    user.Email,
                    IsAdmin = user.UserRoles.Any(link => link.Role.RoleName == "Admin")
                }).SingleOrDefaultAsync();

            if (target is null)
            {
                TempData["UserError"] = "Tài khoản không còn tồn tại.";
                return RedirectToRoute("AdminUsers");
            }
            if (target.IsAdmin)
            {
                TempData["UserError"] = "Không được xóa tài khoản có quyền quản trị.";
                return RedirectToRoute("AdminUsers");
            }

            
            await _context.Database.ExecuteSqlInterpolatedAsync($"""

                DECLARE @uid int = {id};

                -- GraduationRequests được bổ sung sau bản database ban đầu.
                IF OBJECT_ID(N'dbo.GraduationRequests', N'U') IS NOT NULL
                BEGIN
                    -- Không xóa hồ sơ tốt nghiệp của người khác mà tài khoản từng duyệt.
                    EXEC sys.sp_executesql N'
                        IF EXISTS (SELECT 1 FROM dbo.GraduationRequests
                                   WHERE ReviewedByUserId=@uid AND UserId<>@uid)
                            THROW 51001, N''Tài khoản từng kiểm duyệt tốt nghiệp cho người khác; cần xử lý lịch sử kiểm duyệt trước khi xóa.'', 1;
                    ', N'@uid int', @uid=@uid;

                    IF COL_LENGTH(N'dbo.GraduationRequests',N'ReplacesRequestId') IS NOT NULL
                        EXEC sys.sp_executesql N'
                            UPDATE dbo.GraduationRequests SET ReplacesRequestId=NULL
                            WHERE ReplacesRequestId IN
                                (SELECT RequestId FROM dbo.GraduationRequests WHERE UserId=@uid);
                        ', N'@uid int', @uid=@uid;

                    EXEC sys.sp_executesql N'
                        DELETE FROM dbo.GraduationRequests WHERE UserId=@uid;
                    ', N'@uid int', @uid=@uid;
                END;

                -- Xác định dữ liệu do tài khoản sở hữu trước khi xóa.
                SELECT CompanyId INTO #OwnedCompanies FROM dbo.Companies WHERE UserId=@uid;
                SELECT JobPostId INTO #OwnedJobs FROM dbo.JobPosts
                    WHERE CompanyId IN (SELECT CompanyId FROM #OwnedCompanies);
                SELECT AlumniId INTO #OwnedProfiles FROM dbo.AlumniProfiles WHERE UserId=@uid;
                SELECT SurveyId INTO #OwnedSurveys FROM dbo.EmploymentSurveys WHERE CreatedByUserId=@uid;
                SELECT EventId INTO #OwnedEvents FROM dbo.Events WHERE CreatedByUserId=@uid;
                SELECT ConversationId INTO #OwnedChats FROM dbo.MentorConversations
                    WHERE StudentUserId=@uid OR MentorUserId=@uid
                       OR CompanyId IN (SELECT CompanyId FROM #OwnedCompanies);

                -- Xóa tin nhắn trước cuộc hội thoại.
                DELETE FROM dbo.MentorMessages
                    WHERE SenderUserId=@uid OR ConversationId IN (SELECT ConversationId FROM #OwnedChats);
                -- Giữ cuộc trò chuyện của người khác, bỏ liên kết tới tin sắp xóa.
                UPDATE dbo.MentorMessages SET JobPostId=NULL
                    WHERE JobPostId IN (SELECT JobPostId FROM #OwnedJobs);
                DELETE FROM dbo.MentorConversations WHERE ConversationId IN (SELECT ConversationId FROM #OwnedChats);
                DELETE FROM dbo.MentorRequests WHERE StudentUserId=@uid OR MentorUserId=@uid;
                DELETE FROM dbo.MentorProfiles WHERE UserId=@uid;

                DELETE m FROM dbo.AiChatMessages m
                    JOIN dbo.AiChatConversations c ON c.ConversationId=m.ConversationId WHERE c.UserId=@uid;
                DELETE FROM dbo.AiChatConversations WHERE UserId=@uid;
                DELETE m FROM dbo.AiInterviewMessages m
                    JOIN dbo.AiInterviewSessions s ON s.SessionId=m.SessionId WHERE s.UserId=@uid;
                DELETE FROM dbo.AiInterviewSessions WHERE UserId=@uid;

                -- Xóa phản hồi trước danh sách nhận và đợt khảo sát.
                DELETE FROM dbo.EmploymentSurveyResponses
                    WHERE UserId=@uid OR SurveyId IN (SELECT SurveyId FROM #OwnedSurveys);
                DELETE FROM dbo.EmploymentSurveyRecipients
                    WHERE UserId=@uid OR AlumniId IN (SELECT AlumniId FROM #OwnedProfiles)
                       OR SurveyId IN (SELECT SurveyId FROM #OwnedSurveys);
                DELETE FROM dbo.EmploymentSurveys WHERE SurveyId IN (SELECT SurveyId FROM #OwnedSurveys);

                DELETE FROM dbo.EventRegistrations
                    WHERE UserId=@uid OR EventId IN (SELECT EventId FROM #OwnedEvents);
                DELETE FROM dbo.Events WHERE EventId IN (SELECT EventId FROM #OwnedEvents);
                DELETE FROM dbo.Notifications WHERE UserId=@uid;

                DELETE FROM dbo.JobReports
                    WHERE ReporterUserId=@uid OR JobPostId IN (SELECT JobPostId FROM #OwnedJobs);
                -- Lưu báo cáo của người khác; bỏ tham chiếu người xử lý sắp bị xóa.
                UPDATE dbo.JobReports SET HandledByUserId=NULL WHERE HandledByUserId=@uid;

                DELETE FROM dbo.Applications
                    WHERE AlumniId IN (SELECT AlumniId FROM #OwnedProfiles)
                       OR JobPostId IN (SELECT JobPostId FROM #OwnedJobs);
                DELETE FROM dbo.AlumniSkills WHERE AlumniId IN (SELECT AlumniId FROM #OwnedProfiles);
                DELETE FROM dbo.WorkExperiences WHERE AlumniId IN (SELECT AlumniId FROM #OwnedProfiles);
                -- Giữ kinh nghiệm làm việc của người khác, chỉ bỏ liên kết doanh nghiệp.
                IF COL_LENGTH(N'dbo.WorkExperiences',N'CompanyId') IS NOT NULL
                    EXEC(N'UPDATE dbo.WorkExperiences SET CompanyId=NULL
                           WHERE CompanyId IN (SELECT CompanyId FROM #OwnedCompanies);');
                DELETE FROM dbo.JobPosts WHERE JobPostId IN (SELECT JobPostId FROM #OwnedJobs);
                DELETE FROM dbo.Companies WHERE CompanyId IN (SELECT CompanyId FROM #OwnedCompanies);
                DELETE FROM dbo.AlumniProfiles WHERE AlumniId IN (SELECT AlumniId FROM #OwnedProfiles);
                DELETE FROM dbo.UserRoles WHERE UserId=@uid;
                DELETE FROM dbo.Users WHERE UserId=@uid;

                DROP TABLE #OwnedChats;
                DROP TABLE #OwnedEvents;
                DROP TABLE #OwnedSurveys;
                DROP TABLE #OwnedProfiles;
                DROP TABLE #OwnedJobs;
                DROP TABLE #OwnedCompanies;
                """);

            await transaction.CommitAsync();
            TempData["UserSuccess"] = "Đã xóa vĩnh viễn tài khoản và dữ liệu liên quan.";
        }
        catch (Microsoft.Data.SqlClient.SqlException ex) when (ex.Number == 51001)
        {
            TempData["UserError"] = ex.Message;
        }
        catch (Microsoft.Data.SqlClient.SqlException ex)
        {
            _logger.LogError(ex, "Không thể xóa tài khoản {UserId}.", id);
            TempData["UserError"] = "Chưa xóa được tài khoản. Toàn bộ thao tác đã được hoàn tác. Kiểm tra nhật ký để biết bảng hoặc ràng buộc đang chặn.";
        }
        catch (DbUpdateException ex)
        {
            _logger.LogError(ex, "Không thể xóa tài khoản {UserId}.", id);
            TempData["UserError"] = "Chưa xóa được tài khoản. Toàn bộ thao tác đã được hoàn tác.";
        }
        return RedirectToRoute("AdminUsers");
    }
    [HttpPost("/Admin/Users/{id:int}/SetActive",
    Name = "AdminSetUserActive")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetActive(
    [FromRoute] int id,
    [FromForm] bool active)
    {
        var claim = User.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;

        if (!int.TryParse(claim, out var currentUserId))
        {
            return Forbid();
        }

        try
        {
            await using var transaction = await _context.Database
                .BeginTransactionAsync(
                    System.Data.IsolationLevel.Serializable);

            // Kiểm tra người thực hiện vẫn là Admin đang hoạt động.
            var canManage = await _context.Users.AnyAsync(user =>
                user.UserId == currentUserId &&
                user.IsActive &&
                user.UserRoles.Any(link =>
                    link.Role.RoleName == "Admin"));

            if (!canManage)
            {
                return Forbid();
            }

            if (id == currentUserId)
            {
                TempData["UserError"] =
                    "Bạn không thể thay đổi trạng thái tài khoản đang đăng nhập.";

                return RedirectToRoute("AdminUsers");
            }

            var target = await _context.Users
                .Include(user => user.UserRoles)
                    .ThenInclude(link => link.Role)
                .SingleOrDefaultAsync(user => user.UserId == id);

            if (target == null)
            {
                TempData["UserError"] = "Tài khoản không còn tồn tại.";
                return RedirectToRoute("AdminUsers");
            }

            // Giữ nguyên quy định bảo vệ tài khoản Admin.
            if (target.UserRoles.Any(link =>
                    link.Role.RoleName == "Admin"))
            {
                TempData["UserError"] =
                    "Không được khóa hoặc mở khóa tài khoản có quyền quản trị.";

                return RedirectToRoute("AdminUsers");
            }

            target.IsActive = active;

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            TempData["UserSuccess"] = active
                ? "Đã mở khóa tài khoản."
                : "Đã khóa tài khoản.";
        }
        catch (DbUpdateException)
        {
            TempData["UserError"] =
                "Chưa cập nhật được trạng thái. Vui lòng thử lại.";
        }

        return RedirectToRoute("AdminUsers");
    }
}
