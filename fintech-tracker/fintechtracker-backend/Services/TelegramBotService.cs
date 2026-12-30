using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using fintechtracker_backend.Data;
using Telegram.Bot;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Exceptions;

namespace fintechtracker_backend.Services
{
    public class TelegramBotService : BackgroundService
    {
        private readonly ITelegramBotClient _botClient;
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<TelegramBotService> _logger;
        private CancellationTokenSource? _receivingCts;

        public TelegramBotService(
            ITelegramBotClient botClient,
            IServiceProvider serviceProvider,
            ILogger<TelegramBotService> logger)
        {
            _botClient = botClient;
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                // Step 1: Delete webhook ONCE
                _logger.LogInformation("Deleting webhook...");
                await _botClient.DeleteWebhookAsync(
                    dropPendingUpdates: true,
                    cancellationToken: stoppingToken
                );

                // Step 2: Wait for deletion to complete
                await Task.Delay(3000, stoppingToken);

                // Step 3: Verify webhook is gone
                var webhookInfo = await _botClient.GetWebhookInfoAsync(stoppingToken);
                if (!string.IsNullOrEmpty(webhookInfo.Url))
                {
                    _logger.LogError("Failed to delete webhook: {Url}. Another instance may be running.", webhookInfo.Url);
                    return;
                }

                _logger.LogInformation("Webhook deleted successfully. Starting long polling...");

                // Step 4: Create linked cancellation token
                _receivingCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);

                var receiverOptions = new ReceiverOptions
                {
                    AllowedUpdates = new[] { UpdateType.Message },
                    ThrowPendingUpdates = true,
                    Limit = 100
                };

                // Step 5: Start polling
                await _botClient.ReceiveAsync(
                    updateHandler: new DefaultUpdateHandler(HandleUpdateAsync, HandlePollingErrorAsync),
                    receiverOptions: receiverOptions,
                    cancellationToken: _receivingCts.Token
                );
            }
            catch (OperationCanceledException)
            {
                _logger.LogInformation("Bot service was cancelled gracefully");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fatal error in bot service");
            }
        }

        private async Task HandleUpdateAsync(
            ITelegramBotClient botClient,
            Update update,
            CancellationToken cancellationToken)
        {
            try
            {
                if (update.Message is not { } message || message.Text is not { } messageText)
                    return;

                var from = message.From;
                if (from is null) return;

                var messageId = message.MessageId;
                var chatId = message.Chat.Id;
                var telegramUserId = from.Id;

                _logger.LogInformation("Processing message {MessageId} from {UserId}: {Text}",
                    messageId, telegramUserId, messageText);

                using var scope = _serviceProvider.CreateScope();
                var telegramService = scope.ServiceProvider.GetRequiredService<ITelegramService>();

                string response;

                if (messageText.StartsWith("/"))
                {
                    response = await HandleCommandAsync(messageText, telegramUserId, chatId, from, scope.ServiceProvider);
                }
                else
                {
                    // Pass messageId for deduplication
                    response = await telegramService.ProcessMessageAsync(telegramUserId, messageText, messageId);
                }

                // Send response with reply to original message (prevents duplicates)
                await botClient.SendTextMessageAsync(
                    chatId: chatId,
                    text: response,
                    replyToMessageId: messageId,
                    cancellationToken: cancellationToken
                );

                _logger.LogInformation("Response sent for message {MessageId}", messageId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error handling update");
            }
        }

        private Task HandlePollingErrorAsync(
            ITelegramBotClient botClient,
            Exception exception,
            CancellationToken cancellationToken)
        {
            var errorMessage = exception switch
            {
                ApiRequestException { Message: var msg } when msg.Contains("Conflict") =>
                    "CONFLICT ERROR: Another bot instance is running. Stopping this instance.",
                ApiRequestException apiEx =>
                    $"Telegram API Error: {apiEx.ErrorCode} - {apiEx.Message}",
                _ => $"Polling Error: {exception.Message}"
            };

            _logger.LogError(exception, "{ErrorMessage}", errorMessage);

            // CRITICAL: Stop polling immediately on Conflict
            if (exception is ApiRequestException { Message: var conflictMsg } && conflictMsg.Contains("Conflict"))
            {
                _logger.LogCritical("Conflict detected. Cancelling polling to prevent duplicate instances.");
                _receivingCts?.Cancel();
            }

            return Task.CompletedTask;
        }

        private async Task<string> HandleCommandAsync(
            string command,
            long telegramUserId,
            long chatId,
            User user,
            IServiceProvider serviceProvider)
        {
            var parts = command.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var cmd = parts[0].ToLower();

            if (cmd == "/start" && parts.Length > 1 && parts[1].StartsWith("link_"))
            {
                var token = parts[1].Substring("link_".Length);
                var cache = serviceProvider.GetRequiredService<IMemoryCache>();
                var cacheKey = $"tg_link:{token}";

                if (!cache.TryGetValue<int>(cacheKey, out var webUserId))
                {
                    return "❌ Mã liên kết đã hết hạn hoặc không hợp lệ.\nVui lòng quay lại trang Cài đặt trên web và bấm liên kết lại!";
                }

                var db = serviceProvider.GetRequiredService<FinTechDbContext>();
                var webUser = await db.Users.FindAsync(webUserId);
                if (webUser == null)
                {
                    return "❌ Không tìm thấy tài khoản FinTech Tracker tương ứng.";
                }

                var telegramIdStr = telegramUserId.ToString();
                var alreadyLinked = await db.Users
                    .AnyAsync(u => u.TelegramUserId == telegramIdStr && u.UserId != webUserId);

                if (alreadyLinked)
                {
                    return "⚠️ Tài khoản Telegram này đã được liên kết với một tài khoản FinTech Tracker khác.";
                }

                webUser.TelegramUserId = telegramIdStr;
                webUser.TelegramUsername = user.Username;
                webUser.TelegramFirstName = user.FirstName;
                webUser.TelegramLastName = user.LastName;
                webUser.TelegramLinkedAt = DateTime.UtcNow;
                webUser.UpdatedAt = DateTime.UtcNow;

                var telegramUser = await db.TelegramUsers
                    .FirstOrDefaultAsync(t => t.TelegramUserId == telegramUserId);

                if (telegramUser == null)
                {
                    db.TelegramUsers.Add(new Models.TelegramUser
                    {
                        TelegramUserId = telegramUserId,
                        UserId = webUserId,
                        ChatId = chatId,
                        FirstName = user.FirstName,
                        LastName = user.LastName,
                        Username = user.Username,
                        IsActive = true
                    });
                }
                else
                {
                    telegramUser.UserId = webUserId;
                    telegramUser.ChatId = chatId;
                    telegramUser.FirstName = user.FirstName;
                    telegramUser.LastName = user.LastName;
                    telegramUser.Username = user.Username;
                    telegramUser.IsActive = true;
                }

                await db.SaveChangesAsync();
                cache.Remove(cacheKey);

                _logger.LogInformation("Linked Telegram user {TelegramId} to web user {WebUserId} via deep link",
                    telegramUserId, webUserId);

                return $"🎉 Liên kết thành công với FinTech Tracker!\n\n" +
                       $"Xin chào {user.FirstName}, tài khoản Telegram của bạn đã được kết nối với {webUser.Email}.\n\n" +
                       $"✅ Bạn có thể bắt đầu sử dụng ngay:\n" +
                       $"• \"Mua cafe 25k\"\n" +
                       $"• \"Hôm nay tôi chi bao nhiêu?\"\n" +
                       $"• \"Số dư tài khoản?\"\n\n" +
                       $"💡 Quay lại trang web — trạng thái sẽ tự động cập nhật trong vài giây!";
            }

            var response = cmd switch
            {
                "/start" =>
                    "🎉 **Chào mừng đến với FinTech Tracker Bot!**\n\n" +
                    "💬 **Tính năng mới:**\n" +
                    "✅ Ghi chép thu chi tự động\n" +
                    "✅ Xem thống kê tài chính\n" +
                    "✅ Hỏi đáp về chi tiêu\n\n" +
                    "📝 **Ví dụ:**\n" +
                    "• \"Mua cafe 25k\"\n" +
                    "• \"Hôm nay tôi chi bao nhiêu?\"\n" +
                    "• \"Tuần này tôi chi bao nhiêu?\"\n" +
                    "• \"Số dư tài khoản của tôi?\"\n\n" +
                    "💡 Dùng /help để xem thêm hướng dẫn.",

                "/help" =>
                    "📖 **Hướng dẫn sử dụng Bot**\n\n" +
                    "**1️⃣ GHI CHÉP THU CHI:**\n" +
                    "• \"Mua cà phê 25000\"\n" +
                    "• \"Đổ xăng 150k\"\n" +
                    "• \"Ăn sáng 50k\"\n" +
                    "• \"Nhận lương 10tr\"\n\n" +
                    "**2️⃣ XEM THỐNG KÊ:**\n" +
                    "• \"Hôm nay tôi chi bao nhiêu?\"\n" +
                    "• \"Tuần này tôi chi bao nhiêu?\"\n" +
                    "• \"Tháng này tôi chi bao nhiêu?\"\n" +
                    "• \"Thu nhập tháng này?\"\n" +
                    "• \"Số dư tài khoản?\"\n" +
                    "• \"Tôi chi nhiều nhất vào danh mục nào?\"\n\n" +
                    "**3️⃣ LỆNH:**\n" +
                    "• /start - Bắt đầu sử dụng\n" +
                    "• /help - Xem hướng dẫn\n" +
                    "• /stats - Thống kê tổng quan\n\n" +
                    "💬 Hỏi bất cứ điều gì về tài chính của bạn!",

                "/stats" =>
                    "📊 **Thống kê nhanh**\n\n" +
                    "Gửi tin nhắn:\n" +
                    "• \"Thống kê tuần này\"\n" +
                    "• \"Thống kê tháng này\"\n" +
                    "• \"Chi tiêu theo danh mục\"\n" +
                    "• \"Số dư các tài khoản\"",

                _ => "❓ Lệnh không hợp lệ. Sử dụng /help để xem hướng dẫn."
            };

            return response;
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Stopping Telegram bot service...");

            // Cancel the receiving token to stop polling
            _receivingCts?.Cancel();

            await base.StopAsync(cancellationToken);

            _receivingCts?.Dispose();
        }
    }
}