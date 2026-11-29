using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Project.Infastructure.Service
{
    public class EmailService
    {
        private const string SenderEmail = "climberscircle@gmail.com";
        private const string SenderDisplayName = "Climbers' Circle";
        // Replace with your 16-character Gmail App Password for climberscircle@gmail.com
        private const string GmailAppPassword = "kicj hvjk aadl gbhr";

        public async Task SendEmailAsync(string emailTo, string Template, string Subject)
        {
            if (string.IsNullOrWhiteSpace(emailTo))
                return;

            string cleanRecipient = emailTo.Trim();
            string cleanPassword = GmailAppPassword.Replace(" ", "").Trim();
            bool mailTransmittedOnPort465 = false;

            // 1. Try implicit SSL on IPv4 port 465 first (bypasses IPv6 port 587 STARTTLS hang/drop on Windows)
            try
            {
                await SendViaImplicitSslPort465Async(
                    cleanRecipient,
                    Template,
                    Subject,
                    cleanPassword,
                    () => { mailTransmittedOnPort465 = true; });
                return;
            }
            catch (SmtpException)
            {
                if (mailTransmittedOnPort465)
                    return;
                throw;
            }
            catch
            {
                // Never fall back to port 587 if DATA payload was already transmitted on port 465
                // (prevents duplicate emails if QUIT or stream disposal throws an IOException).
                if (mailTransmittedOnPort465)
                    return;
            }

            using var message = new MailMessage();
            message.From = new MailAddress(SenderEmail, SenderDisplayName, Encoding.UTF8);
            message.ReplyToList.Add(new MailAddress(SenderEmail, SenderDisplayName, Encoding.UTF8));
            message.Subject = Subject;
            message.To.Add(new MailAddress(cleanRecipient));
            message.BodyEncoding = Encoding.UTF8;
            message.SubjectEncoding = Encoding.UTF8;

            string plainTextFallback = StripHtmlToPlainText(Template);
            var plainView = AlternateView.CreateAlternateViewFromString(plainTextFallback, Encoding.UTF8, MediaTypeNames.Text.Plain);
            var htmlView = AlternateView.CreateAlternateViewFromString(Template, Encoding.UTF8, MediaTypeNames.Text.Html);
            message.AlternateViews.Add(plainView);
            message.AlternateViews.Add(htmlView);
            message.IsBodyHtml = true;

            using var client = new SmtpClient("smtp.gmail.com")
            {
                Port = 587,
                UseDefaultCredentials = false,
                Credentials = new NetworkCredential(SenderEmail, cleanPassword),
                EnableSsl = true,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = 25000
            };
            await client.SendMailAsync(message);
        }

        private static string StripHtmlToPlainText(string html)
        {
            if (string.IsNullOrWhiteSpace(html)) return "";
            string s = Regex.Replace(html, @"<(style|script)[^>]*>[\s\S]*?</\1>", "", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<(br|p|div|tr|li|h[1-6])[^>]*>", "\r\n", RegexOptions.IgnoreCase);
            s = Regex.Replace(s, @"<[^>]+>", " ");
            s = WebUtility.HtmlDecode(s);
            s = Regex.Replace(s, @"[ \t]+", " ");
            s = Regex.Replace(s, @"(\r?\n\s*){3,}", "\r\n\r\n");
            return s.Trim();
        }

        private static async Task SendViaImplicitSslPort465Async(string emailTo, string htmlBody, string subject, string password, Action? onMailTransmitted = null)
        {
            const string smtpHost = "smtp.gmail.com";
            const int smtpPort = 465;

            IPAddress[] addresses = await Dns.GetHostAddressesAsync(smtpHost);
            IPAddress targetIp = addresses.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork)
                                 ?? addresses.First();

            using var tcpClient = new TcpClient(targetIp.AddressFamily)
            {
                ReceiveTimeout = 25000,
                SendTimeout = 25000
            };

            await tcpClient.ConnectAsync(targetIp, smtpPort);

            using var sslStream = new SslStream(tcpClient.GetStream(), false);
            await sslStream.AuthenticateAsClientAsync(smtpHost, null, SslProtocols.Tls12 | SslProtocols.Tls13, false);

            using var reader = new StreamReader(sslStream, Encoding.ASCII, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
            using var writer = new StreamWriter(sslStream, new UTF8Encoding(false), bufferSize: 4096, leaveOpen: true) { AutoFlush = true, NewLine = "\r\n" };

            static async Task<string> ReadSmtpResponseAsync(StreamReader r)
            {
                var sb = new StringBuilder();
                while (true)
                {
                    string? line = await r.ReadLineAsync();
                    if (line == null)
                        throw new IOException("SMTP server closed the connection unexpectedly.");
                    sb.AppendLine(line);
                    if (line.Length >= 4 && line[3] == ' ')
                        break;
                    if (line.Length < 4)
                        break;
                }
                return sb.ToString().Trim();
            }

            static void EnsureCode(string response, string expectedPrefix, string step)
            {
                if (!response.StartsWith(expectedPrefix, StringComparison.Ordinal))
                {
                    throw new SmtpException($"SMTP {step} failed: {response}");
                }
            }

            string banner = await ReadSmtpResponseAsync(reader);
            EnsureCode(banner, "220", "Greeting");

            await writer.WriteLineAsync("EHLO gmail.com");
            string ehloResp = await ReadSmtpResponseAsync(reader);
            EnsureCode(ehloResp, "250", "EHLO");

            await writer.WriteLineAsync("AUTH LOGIN");
            string authChallenge1 = await ReadSmtpResponseAsync(reader);
            EnsureCode(authChallenge1, "334", "AUTH LOGIN");

            await writer.WriteLineAsync(Convert.ToBase64String(Encoding.ASCII.GetBytes(SenderEmail)));
            string authChallenge2 = await ReadSmtpResponseAsync(reader);
            EnsureCode(authChallenge2, "334", "AUTH Username");

            await writer.WriteLineAsync(Convert.ToBase64String(Encoding.ASCII.GetBytes(password)));
            string authResult = await ReadSmtpResponseAsync(reader);
            if (!authResult.StartsWith("235", StringComparison.Ordinal))
            {
                throw new SmtpException($"Gmail SMTP Authentication failed (535): The App Password for '{SenderEmail}' is invalid or expired. Please generate a valid 16-character Google App Password and update GmailAppPassword in EmailService.cs. Server response: {authResult}");
            }

            await writer.WriteLineAsync($"MAIL FROM:<{SenderEmail}>");
            string mailFromResp = await ReadSmtpResponseAsync(reader);
            EnsureCode(mailFromResp, "250", "MAIL FROM");

            await writer.WriteLineAsync($"RCPT TO:<{emailTo}>");
            string rcptToResp = await ReadSmtpResponseAsync(reader);
            EnsureCode(rcptToResp, "250", "RCPT TO");

            await writer.WriteLineAsync("DATA");
            string dataResp = await ReadSmtpResponseAsync(reader);
            EnsureCode(dataResp, "354", "DATA");

            string encodedSubject = "=?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(subject)) + "?=";
            string plainText = StripHtmlToPlainText(htmlBody);
            string base64Plain = Convert.ToBase64String(Encoding.UTF8.GetBytes(plainText), Base64FormattingOptions.InsertLineBreaks);
            string base64Html = Convert.ToBase64String(Encoding.UTF8.GetBytes(htmlBody), Base64FormattingOptions.InsertLineBreaks);
            string boundary = $"----=_Part_{Guid.NewGuid():N}";

            var mime = new StringBuilder();
            mime.AppendLine($"From: \"{SenderDisplayName}\" <{SenderEmail}>");
            mime.AppendLine($"To: <{emailTo}>");
            mime.AppendLine($"Reply-To: \"{SenderDisplayName}\" <{SenderEmail}>");
            mime.AppendLine($"Subject: {encodedSubject}");
            mime.AppendLine($"Date: {DateTime.UtcNow:R}");
            mime.AppendLine($"Message-ID: <{Guid.NewGuid():N}@gmail.com>");
            mime.AppendLine("MIME-Version: 1.0");
            mime.AppendLine($"Content-Type: multipart/alternative; boundary=\"{boundary}\"");
            mime.AppendLine();
            mime.AppendLine($"--{boundary}");
            mime.AppendLine("Content-Type: text/plain; charset=utf-8");
            mime.AppendLine("Content-Transfer-Encoding: base64");
            mime.AppendLine();
            mime.AppendLine(base64Plain);
            mime.AppendLine();
            mime.AppendLine($"--{boundary}");
            mime.AppendLine("Content-Type: text/html; charset=utf-8");
            mime.AppendLine("Content-Transfer-Encoding: base64");
            mime.AppendLine();
            mime.AppendLine(base64Html);
            mime.AppendLine();
            mime.AppendLine($"--{boundary}--");
            mime.AppendLine(".");

            await writer.WriteAsync(mime.ToString());
            await writer.FlushAsync();
            onMailTransmitted?.Invoke();

            string sendResp = await ReadSmtpResponseAsync(reader);
            EnsureCode(sendResp, "250", "Message Send");

            try
            {
                await writer.WriteLineAsync("QUIT");
                await writer.FlushAsync();
            }
            catch
            {
                // Ignore socket close errors on QUIT after 250 OK
            }
        }
    }
}
