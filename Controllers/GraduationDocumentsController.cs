using System;
using System.IO;
using System.Security.Claims;
using System.Threading.Tasks;
using AlumniJobConnect.Models;
using AlumniJobConnect.Features.GraduationVerification;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AlumniJobConnect.Controllers;
[Authorize][ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public class GraduationDocumentsController:Controller
{
 private readonly AlumniJobConnectContext _db;private readonly IWebHostEnvironment _env;
 public GraduationDocumentsController(AlumniJobConnectContext db,IWebHostEnvironment env){_db=db;_env=env;}
 [HttpGet("/GraduationDocuments/{id:int}")]
 public async Task<IActionResult> Download(int id) {
  if(!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier),out var userId))return Forbid();
  var admin=User.IsInRole("Admin")&&await GraduationData.HasRole(_db,userId,"Admin");
  var alumni=User.IsInRole("Alumni")&&await GraduationData.HasRole(_db,userId,"Alumni");
  if(!admin&&!alumni)return Forbid();
  var row=await GraduationData.Rows(_db).SingleOrDefaultAsync(r=>r.RequestId==id);
  if(row==null || (!admin&&row.UserId!=userId))return NotFound();
  if(row.StoredName!=Path.GetFileName(row.StoredName)||row.StoredName.Contains('\\'))return NotFound();
  var ext=Path.GetExtension(row.StoredName).ToLowerInvariant();
  if(ext is not (".pdf" or ".jpg" or ".png"))return NotFound();
  var path=Path.Combine(GraduationData.Folder(_env),row.StoredName);
  if(!System.IO.File.Exists(path))return NotFound("Không tìm thấy tệp giấy tờ.");
  Response.Headers["X-Content-Type-Options"]="nosniff";
  return PhysicalFile(path,ext==".pdf"?"application/pdf":ext==".png"?"image/png":"image/jpeg",row.DocumentName);
 }
}
