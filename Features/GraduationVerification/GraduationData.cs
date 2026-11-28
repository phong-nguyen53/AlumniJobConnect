using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using AlumniJobConnect.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace AlumniJobConnect.Features.GraduationVerification;

public sealed class GraduationRequestRow
{
    public int RequestId { get; set; }
    public int UserId { get; set; }
    public string FullName { get; set; } = "";
    public string? StudentCode { get; set; }
    public short GraduationYear { get; set; }
    public string DocumentName { get; set; } = "";
    public string StoredName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public string? Notes { get; set; }
    public string State { get; set; } = "";
    public string? AdminNote { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public int? ReplacesRequestId { get; set; }
}

public static class GraduationData
{
    public static string Label(string state) => state switch
    {
        "Approved" => "Đã xác minh",
        "Rejected" => "Cần bổ sung",
        "Cancelled" => "Đã hủy",
        "Superseded" => "Đã thay thế",
        "Pending" => "Chờ kiểm duyệt",
        _ => "Không xác định"
    };
    public static IQueryable<GraduationRequestRow> Rows(AlumniJobConnectContext db) =>
     db.Database.SqlQuery<GraduationRequestRow>($"""
   SELECT r.RequestId,r.UserId,u.FullName,p.StudentCode,r.GraduationYear,
    r.DocumentName,r.StoredName,r.ContentType,r.Notes,r.State,r.AdminNote,
    r.CreatedAtUtc,r.ReviewedAtUtc,r.ClosedAtUtc,r.ReplacesRequestId
   FROM dbo.GraduationRequests r JOIN dbo.Users u ON u.UserId=r.UserId
   LEFT JOIN dbo.AlumniProfiles p ON p.UserId=r.UserId
   """);
    public static async Task<bool> HasRole(AlumniJobConnectContext db, int id, string role) =>
     await db.Users.AsNoTracking().AnyAsync(u => u.UserId == id && u.IsActive &&
      u.UserRoles.Any(r => r.Role.RoleName == role));
    public static string Folder(IWebHostEnvironment env) => Path.Combine(env.ContentRootPath, "App_Data", "graduation-documents");
    public static async Task<(byte[] Bytes, string Extension, string Mime)> ReadDocument(IFormFile file)
    {
        if (file.Length <= 0 || file.Length > 5 * 1024 * 1024) throw new ArgumentException("Giấy tờ phải có dung lượng từ 1 byte đến 5 MB.");
        using var ms = new MemoryStream();
        using var stream = file.OpenReadStream();
        var buffer = new byte[81920]; int read;
        while ((read = await stream.ReadAsync(buffer)) > 0)
        {
            if (ms.Length + read > 5 * 1024 * 1024) throw new ArgumentException("Giấy tờ tối đa 5 MB.");
            await ms.WriteAsync(buffer.AsMemory(0, read));
        }
        var b = ms.ToArray(); var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext == ".pdf" && b.Length >= 5 && b[0] == 37 && b[1] == 80 && b[2] == 68 && b[3] == 70 && b[4] == 45) return (b, ".pdf", "application/pdf");
        if ((ext == ".jpg" || ext == ".jpeg") && b.Length >= 3 && b[0] == 255 && b[1] == 216 && b[2] == 255) return (b, ".jpg", "image/jpeg");
        byte[] png = { 137, 80, 78, 71, 13, 10, 26, 10 };
        if (ext == ".png" && b.Length >= 8 && b.Take(8).SequenceEqual(png)) return (b, ".png", "image/png");
        throw new ArgumentException("Chỉ chấp nhận PDF, JPG hoặc PNG có nội dung đúng định dạng.");
    }
}

public sealed class GraduationEditInput
{
    public int RequestId { get; set; }
    [System.ComponentModel.DataAnnotations.Range(1900, 2100)]
    public int GraduationYear { get; set; }
    [System.ComponentModel.DataAnnotations.StringLength(1000)]
    public string? Notes { get; set; }
    public IFormFile? Document { get; set; }
}
