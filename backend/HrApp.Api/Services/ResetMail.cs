using System.Net;
using System.Net.Mail;

namespace HrApp.Api.Services;

public class ResetMail(IConfiguration config, IWebHostEnvironment env)
{
    public async Task Send(string to, string token)
    {
        var url = (config["ClientUrl"] ?? "http://localhost:4200").TrimEnd('/') + "/login#reset=" + token;
        if (env.IsDevelopment() && string.IsNullOrEmpty(config["Smtp:Host"]))
        {
            // Local demo only. Never return the link through HTTP or write it to logs.
            var dir = config["MailFolder"] ?? Path.Combine(env.ContentRootPath, ".mail");
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(Path.Combine(dir, Guid.NewGuid() + ".txt"),
                $"{to}\n{url}\nСсылка действует 20 минут.");
            return;
        }
        using var smtp = new SmtpClient(config["Smtp:Host"] ?? throw new InvalidOperationException("SMTP missing"),
            config.GetValue<int?>("Smtp:Port") ?? 587) { EnableSsl = true };
        if (config["Smtp:User"] is string login)
            smtp.Credentials = new NetworkCredential(login, config["Smtp:Password"]);
        using var message = new MailMessage(config["Smtp:From"]!, to, "HR Management — восстановление доступа",
            $"Для смены пароля откройте ссылку в течение 20 минут.\n{url}\nЕсли вы не запрашивали смену пароля, проигнорируйте письмо.");
        await smtp.SendMailAsync(message);
    }
}
