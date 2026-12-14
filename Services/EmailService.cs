using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace AlumniJobConnect.Services;

public class EmailService
{
    private readonly IConfiguration _configuration;

    public EmailService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    public async Task SendAsync(
        string recipientEmail,
        string subject,
        string content)
    {
        var senderEmail = _configuration["Email:Sender"];
        var password = _configuration["Email:AppPassword"];

        if (string.IsNullOrWhiteSpace(senderEmail) ||
            string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                "Chưa cấu hình tài khoản gửi email.");
        }

        var message = new MimeMessage();

        message.From.Add(
            new MailboxAddress("VinhUni Connect", senderEmail));

        message.To.Add(
            MailboxAddress.Parse(recipientEmail));

        message.Subject = subject;

        message.Body = new TextPart("plain")
        {
            Text = content
        };

        using var client = new SmtpClient();
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(20));

        await client.ConnectAsync(
            "smtp.gmail.com",
            587,
            SecureSocketOptions.StartTls,
            timeout.Token);

        await client.AuthenticateAsync(
            senderEmail,
            password.Replace(" ", ""),
            timeout.Token);

        await client.SendAsync(message, timeout.Token);

        await client.DisconnectAsync(true, timeout.Token);
    }
}