using System;
using System.IO;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using AlumniJobConnect.Models;
using AlumniJobConnect.Features.GraduationVerification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace AlumniJobConnect.Controllers;
[Authorize(Roles="Alumni")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class GraduationVerificationController : Controller
{
 private readonly AlumniJobConnectContext _db;
 private readonly IWebHostEnvironment _env;
 private readonly ILogger<GraduationVerificationController> _logger;
 public GraduationVerificationController(AlumniJobConnectContext db,IWebHostEnvironment env,ILogger<GraduationVerificationController> logger) { _db=db;_env=env;_logger=logger; }
 private int UserId => int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var id)?id:0;
 [HttpGet("/GraduationVerification")]
 public async Task<IActionResult> Index() {
  if(!await GraduationData.HasRole(_db,UserId,"Alumni"))return Forbid();
  return View(await GraduationData.Rows(_db).Where(r=>r.UserId==UserId).OrderByDescending(r=>r.RequestId).ToListAsync());
 }
 [HttpPost("/GraduationVerification/Submit")]
 [ValidateAntiForgeryToken]
 [RequestSizeLimit(6*1024*1024)]
 public async Task<IActionResult> Submit(int graduationYear,IFormFile? document,string? notes)
 {
  var id=UserId;
  if(!await GraduationData.HasRole(_db,id,"Alumni"))return Forbid();
  notes=notes?.Trim();
  if(!ModelState.IsValid || graduationYear<1900 || graduationYear>DateTime.UtcNow.AddHours(7).Year || document==null || notes?.Length>1000) {
   TempData["Error"]="Nhập năm tốt nghiệp hợp lệ, giấy tờ và ghi chú tối đa 1.000 ký tự.";return RedirectToAction(nameof(Index));
  }
  (byte[] Bytes,string Extension,string Mime) upload;
  try { upload=await GraduationData.ReadDocument(document); }
  catch(ArgumentException ex) {TempData["Error"]=ex.Message;return RedirectToAction(nameof(Index));}
  var original=Path.GetFileName(document.FileName.Replace('\\','/'));
  if(string.IsNullOrWhiteSpace(original)||original.Length>255) {TempData["Error"]="Tên tệp không hợp lệ hoặc dài quá 255 ký tự.";return RedirectToAction(nameof(Index));}
  string? path=null;bool committed=false;
  try {
   await using var tx=await _db.Database.BeginTransactionAsync();
   var profile=await _db.Database.SqlQuery<int>($"""
    SELECT AlumniId AS [Value] FROM dbo.AlumniProfiles WITH(UPDLOCK,HOLDLOCK) WHERE UserId={id}
    """).SingleOrDefaultAsync();
   if(profile==0) {TempData["Error"]="Hãy lưu hồ sơ cá nhân trước khi gửi yêu cầu.";return RedirectToAction(nameof(Index));}
   if(await _db.Database.SqlQuery<int>($"""
    SELECT COUNT(*) AS [Value] FROM dbo.GraduationRequests WHERE UserId={id} AND State IN ('Pending','Approved')
    """).SingleAsync()>0) {
    TempData["Error"]="Bạn đã có yêu cầu chờ duyệt hoặc đã được xác minh.";return RedirectToAction(nameof(Index));
   }
   var stored=Guid.NewGuid().ToString("N")+upload.Extension;
   Directory.CreateDirectory(GraduationData.Folder(_env));path=Path.Combine(GraduationData.Folder(_env),stored);
   await System.IO.File.WriteAllBytesAsync(path,upload.Bytes);
   await _db.Database.ExecuteSqlInterpolatedAsync($"""
    INSERT dbo.GraduationRequests(UserId,GraduationYear,DocumentName,StoredName,ContentType,Notes)
    VALUES({id},{graduationYear},{original},{stored},{upload.Mime},{notes});
    """);
   await tx.CommitAsync();committed=true;
   TempData["Success"]="Đã gửi giấy tờ. Hồ sơ đang chờ quản trị viên kiểm duyệt.";
  } catch(Exception ex) {
   _logger.LogError(ex,"Không thể gửi yêu cầu tốt nghiệp của {UserId}",id);
   TempData["Error"]="Chưa gửi được yêu cầu. Vui lòng thử lại.";
  } finally {if(!committed && path!=null) {try{System.IO.File.Delete(path);}catch(Exception ex){_logger.LogWarning(ex,"Chưa dọn được tệp yêu cầu thất bại");}}}
  return RedirectToAction(nameof(Index));
 }

 [HttpGet("/GraduationVerification/Edit/{id:int}")]
 public async Task<IActionResult> Edit(int id)
 {
  var userId=UserId;
  if(!await GraduationData.HasRole(_db,userId,"Alumni"))return Forbid();
  var row=await GraduationData.Rows(_db).SingleOrDefaultAsync(r=>r.RequestId==id && r.UserId==userId);
  if(row==null)return NotFound();
  if(row.State!="Pending") {
   TempData["Error"]="Chỉ được chỉnh sửa yêu cầu đang chờ kiểm duyệt.";
   return RedirectToAction(nameof(Index));
  }
  ViewBag.DocumentName=row.DocumentName;
  return View(new GraduationEditInput{RequestId=row.RequestId,GraduationYear=row.GraduationYear,Notes=row.Notes});
 }

 [HttpPost("/GraduationVerification/Edit/{id:int}")]
 [ValidateAntiForgeryToken]
 [RequestSizeLimit(6*1024*1024)]
 public async Task<IActionResult> Edit(int id,GraduationEditInput input)
 {
  var userId=UserId;
  if(!await GraduationData.HasRole(_db,userId,"Alumni"))return Forbid();
  if(id!=input.RequestId)return BadRequest();
  var previous=await GraduationData.Rows(_db).SingleOrDefaultAsync(r=>r.RequestId==id && r.UserId==userId);
  if(previous==null)return NotFound();
  if(previous.State!="Pending") {
   TempData["Error"]="Yêu cầu đã được xử lý, hủy hoặc thay thế. Vui lòng kiểm tra lịch sử.";
   return RedirectToAction(nameof(Index));
  }
  input.Notes=input.Notes?.Trim();
  if(input.GraduationYear>DateTime.UtcNow.AddHours(7).Year)
   ModelState.AddModelError(nameof(input.GraduationYear),"Năm tốt nghiệp không được lớn hơn năm hiện tại.");
  (byte[] Bytes,string Extension,string Mime)? upload=null;
  string? original=null;
  if(input.Document!=null) {
   try {
    upload=await GraduationData.ReadDocument(input.Document);
    original=Path.GetFileName(input.Document.FileName.Replace('\\','/'));
    if(string.IsNullOrWhiteSpace(original)||original.Length>255)
     ModelState.AddModelError(nameof(input.Document),"Tên giấy tờ phải có từ 1 đến 255 ký tự.");
   }catch(ArgumentException ex){ModelState.AddModelError(nameof(input.Document),ex.Message);}
  }
  if(!ModelState.IsValid){ViewBag.DocumentName=previous.DocumentName;return View(input);}
  string? newPath=null;bool committed=false;
  try {
   await using var tx=await _db.Database.BeginTransactionAsync();
   // Cùng thứ tự khóa với gửi mới và admin duyệt: hồ sơ trước, yêu cầu sau.
   var profile=await _db.Database.SqlQuery<int>($"""
    SELECT AlumniId AS [Value] FROM dbo.AlumniProfiles WITH(UPDLOCK,HOLDLOCK) WHERE UserId={userId}
    """).SingleOrDefaultAsync();
   if(profile==0 || !await GraduationData.HasRole(_db,userId,"Alumni"))return Forbid();
   // Chuyển bản trước sang Superseded, không chỉnh đè dữ liệu/giấy tờ cũ.
   var changed=await _db.Database.ExecuteSqlInterpolatedAsync($"""
    UPDATE dbo.GraduationRequests SET State='Superseded',ClosedAtUtc=SYSUTCDATETIME()
    WHERE RequestId={id} AND UserId={userId} AND State='Pending';
    """);
   if(changed==0) {
    TempData["Error"]="Yêu cầu vừa được xử lý hoặc thay thế. Thay đổi chưa được lưu.";
    return RedirectToAction(nameof(Index));
   }
   string stored=previous.StoredName,documentName=previous.DocumentName,mime=previous.ContentType;
   if(upload.HasValue) {
    var file=upload.Value;
    stored=Guid.NewGuid().ToString("N")+file.Extension;
    documentName=original!;mime=file.Mime;
    Directory.CreateDirectory(GraduationData.Folder(_env));
    newPath=Path.Combine(GraduationData.Folder(_env),stored);
    await System.IO.File.WriteAllBytesAsync(newPath,file.Bytes);
   }else if(previous.StoredName!=Path.GetFileName(previous.StoredName)
       || previous.StoredName.Contains('\\')
       || !System.IO.File.Exists(Path.Combine(GraduationData.Folder(_env),previous.StoredName))) {
    ModelState.AddModelError(nameof(input.Document),"Giấy tờ cũ không còn trên máy chủ. Vui lòng chọn tệp mới.");
    ViewBag.DocumentName=previous.DocumentName;return View(input);
   }
   await _db.Database.ExecuteSqlInterpolatedAsync($"""
    INSERT dbo.GraduationRequests(UserId,GraduationYear,DocumentName,StoredName,ContentType,Notes,ReplacesRequestId)
    VALUES({userId},{input.GraduationYear},{documentName},{stored},{mime},{input.Notes},{id});
    """);
   await tx.CommitAsync();committed=true;
   TempData["Success"]="Đã lưu chỉnh sửa và gửi bản mới để kiểm duyệt. Bản trước được giữ trong lịch sử.";
  }catch(Exception ex) {
   _logger.LogError(ex,"Không thể sửa yêu cầu {RequestId} của {UserId}",id,userId);
   ModelState.AddModelError("","Chưa lưu được thay đổi. Vui lòng thử lại và chọn lại tệp mới nếu có.");
   ViewBag.DocumentName=previous.DocumentName;return View(input);
  }finally {
   if(!committed&&newPath!=null){try{System.IO.File.Delete(newPath);}catch(Exception ex){_logger.LogWarning(ex,"Chưa dọn được tệp chỉnh sửa thất bại");}}
  }
  return RedirectToAction(nameof(Index));
 }

 [HttpPost("/GraduationVerification/Cancel/{id:int}")]
 [ValidateAntiForgeryToken]
 public async Task<IActionResult> Cancel(int id)
 {
  var userId=UserId;
  if(!await GraduationData.HasRole(_db,userId,"Alumni"))return Forbid();
  try {
   await using var tx=await _db.Database.BeginTransactionAsync();
   var profile=await _db.Database.SqlQuery<int>($"""
    SELECT AlumniId AS [Value] FROM dbo.AlumniProfiles WITH(UPDLOCK,HOLDLOCK) WHERE UserId={userId}
    """).SingleOrDefaultAsync();
   if(profile==0 || !await GraduationData.HasRole(_db,userId,"Alumni"))return Forbid();
   var changed=await _db.Database.ExecuteSqlInterpolatedAsync($"""
    UPDATE dbo.GraduationRequests SET State='Cancelled',ClosedAtUtc=SYSUTCDATETIME()
    WHERE RequestId={id} AND UserId={userId} AND State='Pending';
    """);
   if(changed==0){TempData["Error"]="Không thể hủy: yêu cầu không thuộc tài khoản của bạn hoặc đã được xử lý.";return RedirectToAction(nameof(Index));}
   await tx.CommitAsync();
   TempData["Success"]="Đã hủy yêu cầu. Bạn có thể gửi lại giấy tờ khi cần.";
  }catch(Exception ex){_logger.LogError(ex,"Không thể hủy yêu cầu {RequestId}",id);TempData["Error"]="Chưa hủy được yêu cầu. Vui lòng thử lại.";}
  return RedirectToAction(nameof(Index));
 }

}
