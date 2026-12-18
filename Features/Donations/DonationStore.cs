using AlumniJobConnect.Models;
using Microsoft.EntityFrameworkCore;

namespace AlumniJobConnect.Features.Donations;

// Dùng EF Core 9 để đọc các bảng mới, không phải scaffold lại DbContext.
public sealed class DonationStore
{
    private readonly AlumniJobConnectContext _db;
    public DonationStore(AlumniJobConnectContext db) => _db = db;

    public Task<CampaignStats?> CampaignAsync(int id) =>
        _db.Database.SqlQuery<CampaignStats>($"""
        SELECT c.*,
          ISNULL((SELECT SUM(d.Amount) FROM dbo.Donations d
             WHERE d.CampaignId=c.CampaignId AND d.State=N'Confirmed'),0) AS ConfirmedAmount,
          (SELECT COUNT(*) FROM dbo.Donations d
             WHERE d.CampaignId=c.CampaignId AND d.State=N'Confirmed') AS ConfirmedCount
        FROM dbo.DonationCampaigns c WHERE c.CampaignId={id}
        """).SingleOrDefaultAsync();

    public Task<List<CampaignStats>> ListAsync(int page) =>
        _db.Database.SqlQuery<CampaignStats>($"""
        SELECT c.*,
          ISNULL((SELECT SUM(d.Amount) FROM dbo.Donations d
             WHERE d.CampaignId=c.CampaignId AND d.State=N'Confirmed'),0) AS ConfirmedAmount,
          (SELECT COUNT(*) FROM dbo.Donations d
             WHERE d.CampaignId=c.CampaignId AND d.State=N'Confirmed') AS ConfirmedCount
        FROM dbo.DonationCampaigns c
        ORDER BY c.CampaignId DESC OFFSET {(page-1)*20} ROWS FETCH NEXT 21 ROWS ONLY
        """).ToListAsync();

    public Task<List<DonationRow>> ContributionsAsync(int campaignId, int userId, bool admin, int page) =>
        _db.Database.SqlQuery<DonationRow>($"""
        SELECT d.*, u.FullName, c.Title AS CampaignTitle
        FROM dbo.Donations d JOIN dbo.Users u ON u.UserId=d.UserId
        JOIN dbo.DonationCampaigns c ON c.CampaignId=d.CampaignId
        WHERE ({admin}=1 OR d.UserId={userId})
          AND ({campaignId}=0 OR d.CampaignId={campaignId})
        ORDER BY d.DonationId DESC OFFSET {(page-1)*20} ROWS FETCH NEXT 21 ROWS ONLY
        """).ToListAsync();

    public Task<DonationRow?> DonationAsync(int id, int userId) =>
        _db.Database.SqlQuery<DonationRow>($"""
        SELECT d.*,u.FullName,c.Title AS CampaignTitle
        FROM dbo.Donations d JOIN dbo.Users u ON u.UserId=d.UserId
        JOIN dbo.DonationCampaigns c ON c.CampaignId=d.CampaignId
        WHERE d.DonationId={id} AND d.UserId={userId}
        """).SingleOrDefaultAsync();
}
