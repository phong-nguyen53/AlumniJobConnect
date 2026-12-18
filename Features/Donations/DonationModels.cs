using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace AlumniJobConnect.Features.Donations;

public static class DonationLabels
{
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
    public static string State(string value) => value switch {
        "AwaitingTransfer" => "Chờ chuyển khoản",
        "Pending" => "Chờ xác nhận",
        "Confirmed" => "Đã nhận tiền",
        "Rejected" => "Chưa xác minh được",
        "Cancelled" => "Đã hủy đăng ký",
        _ => value
    };
    public static string Money(decimal value) =>
        value.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) + " ₫";
}
public sealed class CampaignStats
{
    public int CampaignId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public DateOnly StartsOn { get; set; }
    public DateOnly EndsOn { get; set; }
    public decimal? TargetAmount { get; set; }
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountHolder { get; set; } = "";
    public string? QrImagePath { get; set; }
    public bool IsClosed { get; set; }
    public int CreatedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public int Version { get; set; }
    [NotMapped] public bool IsOpen => !IsClosed && StartsOn <= DonationLabels.Today && EndsOn >= DonationLabels.Today;
    [NotMapped] public string StateLabel => IsClosed ? "Đã đóng" :
        StartsOn > DonationLabels.Today ? "Chưa mở" :
        EndsOn < DonationLabels.Today ? "Hết hạn" : "Đang mở";
    public decimal ConfirmedAmount { get; set; }
    public int ConfirmedCount { get; set; }
}
public sealed class CampaignInput
{
    [Required, StringLength(200)] public string Title { get; set; } = "";
    [Required, StringLength(4000)] public string Description { get; set; } = "";
    [DataType(DataType.Date)] public DateOnly StartsOn { get; set; } = DonationLabels.Today;
    [DataType(DataType.Date)] public DateOnly EndsOn { get; set; } = DonationLabels.Today.AddDays(30);
    [Range(typeof(decimal),"1","1000000000000")] public decimal? TargetAmount { get; set; }
    [Required, StringLength(150)] public string BankName { get; set; } = "";
    [Required, StringLength(50)] public string AccountNumber { get; set; } = "";
    [Required, StringLength(150)] public string AccountHolder { get; set; } = "";
    [StringLength(250)] public string? QrImagePath { get; set; }
}
public sealed class DonationInput
{
    public int CampaignId { get; set; }
    // Gửi lại cùng form không tạo thêm khoản đóng góp.
    public Guid RequestId { get; set; } = Guid.NewGuid();
    [Range(typeof(decimal),"1000","1000000000",ErrorMessage="Số tiền từ 1.000 đến 1.000.000.000 đồng.")]
    public decimal Amount { get; set; }
    [StringLength(1000)] public string? Note { get; set; }
}
public sealed class DonationRow
{
    public int DonationId { get; set; }
    public int CampaignId { get; set; }
    public int UserId { get; set; }
    public decimal Amount { get; set; }
    public string TransferCode { get; set; } = "";
    public string State { get; set; } = "";
    public string? TransferReference { get; set; }
    public string? BankTransactionId { get; set; }
    public string? Note { get; set; }
    public string? AdminNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? HandledAt { get; set; }
    public int? HandledByUserId { get; set; }
    public int Version { get; set; }
    public string FullName { get; set; } = "";
    public string CampaignTitle { get; set; } = "";
}
public sealed class CampaignPage
{
    public CampaignStats Campaign { get; set; } = new();
    public DonationInput Input { get; set; } = new();
}
public sealed class PaymentPage
{
    public CampaignStats Campaign { get; set; } = new();
    public DonationRow Donation { get; set; } = new();
}

public sealed class DonationReceipt
{
    public int UserId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public decimal Amount { get; set; }
    public string TransferCode { get; set; } = "";
    public string Title { get; set; } = "";
}
