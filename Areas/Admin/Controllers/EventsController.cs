using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AlumniJobConnect.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace AlumniJobConnect.Areas.Admin.Controllers
{
    [Area("Admin")]
    [Authorize(Roles = "Admin")]
    public class EventsController : Controller
    {
        private readonly AlumniJobConnectContext _context;

        public EventsController(AlumniJobConnectContext context)
        {
            _context = context;
        }

        // Kiểm tra tài khoản quản trị đang đăng nhập.
        private async Task<int?> GetAdminIdAsync()
        {
            var value = User.FindFirstValue(ClaimTypes.NameIdentifier);

            if (!int.TryParse(value, out var userId))
            {
                return null;
            }

            var isAdmin = await _context.Users
                .AsNoTracking()
                .AnyAsync(u =>
                    u.UserId == userId
                    && u.IsActive
                    && u.UserRoles.Any(r => r.Role.RoleName == "Admin"));

            return isAdmin ? userId : null;
        }

        // Giữ tương thích với ô chọn người tạo trong View hiện tại.
        private async Task FillCreatorAsync(int userId)
        {
            var users = await _context.Users
                .AsNoTracking()
                .Where(u => u.UserId == userId)
                .Select(u => new
                {
                    u.UserId,
                    u.FullName
                })
                .ToListAsync();

            ViewData["CreatedByUserId"] = new SelectList(
                users,
                "UserId",
                "FullName",
                userId);
        }

        private void ValidateEvent(Event item)
        {
            // Form chỉ nhập thông tin sự kiện, không nhập đối tượng User.
            ModelState.Remove(nameof(Event.CreatedByUser));

            item.EventName = item.EventName?.Trim() ?? "";
            item.Description = item.Description?.Trim();
            item.Location = item.Location?.Trim();

            if (string.IsNullOrWhiteSpace(item.EventName))
            {
                ModelState.AddModelError(
                    nameof(Event.EventName),
                    "Vui lòng nhập tên sự kiện.");
            }

            if (item.StartAt == default)
            {
                ModelState.AddModelError(
                    nameof(Event.StartAt),
                    "Vui lòng nhập thời gian bắt đầu.");
            }

            if (item.EndAt.HasValue
                && item.EndAt.Value < item.StartAt)
            {
                ModelState.AddModelError(
                    nameof(Event.EndAt),
                    "Thời gian kết thúc phải bằng hoặc sau thời gian bắt đầu.");
            }

            if (item.RegistrationDeadline.HasValue
                && item.RegistrationDeadline.Value > item.StartAt)
            {
                ModelState.AddModelError(
                    nameof(Event.RegistrationDeadline),
                    "Hạn đăng ký phải bằng hoặc trước thời gian bắt đầu.");
            }

            if (item.Capacity.HasValue && item.Capacity.Value <= 0)
            {
                ModelState.AddModelError(
                    nameof(Event.Capacity),
                    "Số lượng người tham gia phải lớn hơn 0.");
            }

            if (item.EventStatus is not (
                "Draft"
                or "Upcoming"
                or "Ongoing"
                or "Completed"
                or "Cancelled"))
            {
                ModelState.AddModelError(
                    nameof(Event.EventStatus),
                    "Trạng thái sự kiện không hợp lệ.");
            }
        }

        // GET: Admin/Events
        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var adminId = await GetAdminIdAsync();

            if (!adminId.HasValue)
            {
                return Forbid();
            }

            var events = await _context.Events
                .AsNoTracking()
                .Include(e => e.CreatedByUser)
                .OrderByDescending(e => e.CreatedAt)
                .ThenByDescending(e => e.EventId)
                .ToListAsync();

            return View(events);
        }

        // GET: Admin/Events/Details/5
        [HttpGet]
        public async Task<IActionResult> Details(int? id)
        {
            if (!(await GetAdminIdAsync()).HasValue)
            {
                return Forbid();
            }

            if (!id.HasValue)
            {
                return NotFound();
            }

            var item = await _context.Events
                .AsNoTracking()
                .Include(e => e.CreatedByUser)
                .FirstOrDefaultAsync(e => e.EventId == id.Value);

            if (item == null)
            {
                return NotFound();
            }

            return View(item);
        }

        // GET: Admin/Events/Create
        [HttpGet]
        public async Task<IActionResult> Create()
        {
            var adminId = await GetAdminIdAsync();

            if (!adminId.HasValue)
            {
                return Forbid();
            }

            var item = new Event
            {
                CreatedByUserId = adminId.Value,
                StartAt = DateTime.Now.AddDays(1),
                EventStatus = "Upcoming"
            };

            await FillCreatorAsync(adminId.Value);

            return View(item);
        }

        // POST: Admin/Events/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(
            [Bind(
                "EventName,Description,Location,StartAt,EndAt," +
                "RegistrationDeadline,Capacity,EventStatus")]
            Event input)
        {
            var adminId = await GetAdminIdAsync();

            if (!adminId.HasValue)
            {
                return Forbid();
            }

            // Người tạo và ngày tạo do máy chủ xác định.
            input.CreatedByUserId = adminId.Value;
            input.CreatedAt = DateTime.Now;

            ValidateEvent(input);

            if (ModelState.IsValid)
            {
                _context.Events.Add(input);
                await _context.SaveChangesAsync();

                return RedirectToAction(nameof(Index));
            }

            await FillCreatorAsync(adminId.Value);

            return View(input);
        }

        // GET: Admin/Events/Edit/5
        [HttpGet]
        public async Task<IActionResult> Edit(int? id)
        {
            if (!(await GetAdminIdAsync()).HasValue)
            {
                return Forbid();
            }

            if (!id.HasValue)
            {
                return NotFound();
            }

            var item = await _context.Events
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.EventId == id.Value);

            if (item == null)
            {
                return NotFound();
            }

            await FillCreatorAsync(item.CreatedByUserId);

            return View(item);
        }

        // POST: Admin/Events/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
            int id,
            [Bind(
                "EventId,EventName,Description,Location,StartAt,EndAt," +
                "RegistrationDeadline,Capacity,EventStatus")]
            Event input)
        {
            if (!(await GetAdminIdAsync()).HasValue)
            {
                return Forbid();
            }

            if (id != input.EventId)
            {
                return BadRequest();
            }

            var item = await _context.Events
                .FirstOrDefaultAsync(e => e.EventId == id);

            if (item == null)
            {
                return NotFound();
            }

            // Giữ thông tin gốc, không nhận thay đổi từ form.
            input.CreatedByUserId = item.CreatedByUserId;
            input.CreatedAt = item.CreatedAt;

            ValidateEvent(input);

            if (ModelState.IsValid)
            {
                item.EventName = input.EventName;
                item.Description = input.Description;
                item.Location = input.Location;
                item.StartAt = input.StartAt;
                item.EndAt = input.EndAt;
                item.RegistrationDeadline = input.RegistrationDeadline;
                item.Capacity = input.Capacity;
                item.EventStatus = input.EventStatus;

                try
                {
                    await _context.SaveChangesAsync();

                    return RedirectToAction(nameof(Index));
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!await _context.Events
                        .AnyAsync(e => e.EventId == id))
                    {
                        return NotFound();
                    }

                    throw;
                }
            }

            await FillCreatorAsync(item.CreatedByUserId);

            return View(input);
        }

        // GET: Admin/Events/Delete/5
        [HttpGet]
        public async Task<IActionResult> Delete(int? id)
        {
            if (!(await GetAdminIdAsync()).HasValue)
            {
                return Forbid();
            }

            if (!id.HasValue)
            {
                return NotFound();
            }

            var item = await _context.Events
                .AsNoTracking()
                .Include(e => e.CreatedByUser)
                .FirstOrDefaultAsync(e => e.EventId == id.Value);

            if (item == null)
            {
                return NotFound();
            }

            return View(item);
        }

        // POST: Admin/Events/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            if (!(await GetAdminIdAsync()).HasValue)
            {
                return Forbid();
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            var item = await _context.Events
                .FirstOrDefaultAsync(e => e.EventId == id);

            if (item == null)
            {
                return NotFound();
            }

            var registrations = await _context.EventRegistrations
                .Where(r => r.EventId == id)
                .ToListAsync();

            _context.EventRegistrations.RemoveRange(registrations);
            await _context.SaveChangesAsync();

            _context.Events.Remove(item);
            await _context.SaveChangesAsync();

            await transaction.CommitAsync();

            return RedirectToAction(nameof(Index));
        }
    }
}