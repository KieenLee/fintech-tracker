using System.Globalization;
using System.Text.RegularExpressions;
using fintechtracker_backend.Data;
using fintechtracker_backend.DTOs;
using fintechtracker_backend.Models;
using Microsoft.EntityFrameworkCore;

namespace fintechtracker_backend.Repositories
{
    public class AccountRepository : IAccountRepository
    {
        private readonly FinTechDbContext _context;
        private static readonly HashSet<string> ValidAccountTypes = new(StringComparer.OrdinalIgnoreCase)
        {
            "cash", "bank_account", "e_wallet", "credit_card"
        };

        public AccountRepository(FinTechDbContext context)
        {
            _context = context;
        }

        public async Task<IEnumerable<AccountDto>> GetUserAccountsAsync(int userId)
        {
            return await _context.Accounts
                .Where(a => a.UserId == userId && a.IsActive == true)
                .OrderBy(a => a.AccountName)
                .Select(a => new AccountDto
                {
                    AccountId = a.AccountId,
                    AccountName = a.AccountName,
                    AccountType = a.AccountType,
                    CurrentBalance = a.CurrentBalance,
                    CurrencyCode = a.CurrencyCode ?? string.Empty,
                    AccountColor = a.AccountColor
                })
                .ToListAsync();
        }

        public async Task<AccountDto?> GetAccountByIdAsync(int accountId, int userId)
        {
            return await _context.Accounts
                .Where(a => a.AccountId == accountId && a.UserId == userId)
                .Select(a => new AccountDto
                {
                    AccountId = a.AccountId,
                    AccountName = a.AccountName,
                    AccountType = a.AccountType,
                    CurrentBalance = a.CurrentBalance,
                    CurrencyCode = a.CurrencyCode ?? string.Empty,
                    AccountColor = a.AccountColor
                })
                .FirstOrDefaultAsync();
        }

        public async Task<AccountDto> CreateAccountAsync(int userId, CreateAccountDto dto)
        {
            var accountType = ValidAccountTypes.Contains(dto.AccountType ?? string.Empty)
                ? dto.AccountType!.ToLower()
                : "cash";

            var currency = string.IsNullOrWhiteSpace(dto.CurrencyCode)
                ? "VND"
                : dto.CurrencyCode.Trim().ToUpper().Substring(0, Math.Min(3, dto.CurrencyCode.Trim().Length));

            var account = new Account
            {
                UserId = userId,
                AccountName = dto.AccountName.Trim(),
                AccountType = accountType,
                CurrentBalance = dto.CurrentBalance,
                CurrencyCode = currency,
                AccountColor = string.IsNullOrWhiteSpace(dto.AccountColor) ? "#10B981" : dto.AccountColor.Trim(),
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };

            _context.Accounts.Add(account);
            await _context.SaveChangesAsync();

            return new AccountDto
            {
                AccountId = account.AccountId,
                UserId = account.UserId,
                AccountName = account.AccountName,
                AccountType = account.AccountType,
                CurrentBalance = account.CurrentBalance,
                CurrencyCode = account.CurrencyCode ?? "VND",
                AccountColor = account.AccountColor
            };
        }

        public async Task<AccountDto> EnsureDefaultAccountAsync(int userId)
        {
            var existing = await _context.Accounts
                .Where(a => a.UserId == userId && a.IsActive == true)
                .OrderBy(a => a.AccountId)
                .FirstOrDefaultAsync();

            if (existing != null)
            {
                return new AccountDto
                {
                    AccountId = existing.AccountId,
                    UserId = existing.UserId,
                    AccountName = existing.AccountName,
                    AccountType = existing.AccountType,
                    CurrentBalance = existing.CurrentBalance,
                    CurrencyCode = existing.CurrencyCode ?? "VND",
                    AccountColor = existing.AccountColor
                };
            }

            return await CreateAccountAsync(userId, new CreateAccountDto
            {
                AccountName = "Tiền mặt",
                AccountType = "cash",
                CurrentBalance = 0,
                CurrencyCode = "VND",
                AccountColor = "#10B981"
            });
        }

        public async Task<AccountDto?> TryCreateAccountFromChatAsync(int userId, string messageText)
        {
            if (string.IsNullOrWhiteSpace(messageText))
                return null;

            var trimmed = messageText.Trim();
            // Match: "tạo ví Momo 500k", "thêm ví Vietcombank 2tr", "create wallet Cash 100000"
            var match = Regex.Match(
                trimmed,
                @"^(?:tạo|tao|thêm|them|create|add)\s+(?:ví|vi|tài khoản|tai khoan|wallet|account)(?:\s+mới|\s+moi)?\s+(.+)$",
                RegexOptions.IgnoreCase);

            if (!match.Success)
                return null;

            var rest = match.Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(rest))
                return null;

            decimal balance = 0;
            var namePart = rest;

            // Optional trailing balance: e.g. "500k", "1.5tr", "2 triệu", "500.000", "500000đ"
            var amountMatch = Regex.Match(
                rest,
                @"\s+(?:số\s*dư\s+|so\s*du\s+)?(\d+(?:[.,]\d+)?)\s*(k|nghìn|nghin|tr|triệu|trieu|m|đ|d|vnd)?$",
                RegexOptions.IgnoreCase);

            if (amountMatch.Success)
            {
                var rawNum = amountMatch.Groups[1].Value;
                var unit = amountMatch.Groups[2].Value.ToLower();

                if (unit is "k" or "nghìn" or "nghin")
                {
                    if (decimal.TryParse(rawNum.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
                        balance = val * 1000m;
                }
                else if (unit is "tr" or "triệu" or "trieu" or "m")
                {
                    if (decimal.TryParse(rawNum.Replace(',', '.'), NumberStyles.Any, CultureInfo.InvariantCulture, out var val))
                        balance = val * 1000000m;
                }
                else
                {
                    var normalized = rawNum.Replace(".", "").Replace(",", "");
                    decimal.TryParse(normalized, out balance);
                }

                namePart = rest.Substring(0, amountMatch.Index).Trim();
            }

            if (string.IsNullOrWhiteSpace(namePart))
                return null;

            // Avoid creating duplicate name for the same user
            var duplicate = await _context.Accounts
                .FirstOrDefaultAsync(a => a.UserId == userId && a.IsActive == true && a.AccountName.ToLower() == namePart.ToLower());
            if (duplicate != null)
            {
                return new AccountDto
                {
                    AccountId = duplicate.AccountId,
                    UserId = duplicate.UserId,
                    AccountName = duplicate.AccountName,
                    AccountType = duplicate.AccountType,
                    CurrentBalance = duplicate.CurrentBalance,
                    CurrencyCode = duplicate.CurrencyCode ?? "VND",
                    AccountColor = duplicate.AccountColor
                };
            }

            var lower = namePart.ToLower();
            var accountType = "cash";
            if (Regex.IsMatch(lower, @"momo|zalopay|vnpay|shopeepay|viettelpay|e[\s_-]?wallet|ví điện tử"))
                accountType = "e_wallet";
            else if (Regex.IsMatch(lower, @"vietcombank|vcb|mbbank|\bmb\b|techcombank|tcb|bidv|agribank|\bacb\b|tpbank|vpbank|sacombank|hdbank|vib|ngân hàng|ngan hang|bank"))
                accountType = "bank_account";
            else if (Regex.IsMatch(lower, @"credit|visa|mastercard|thẻ tín dụng|the tin dung"))
                accountType = "credit_card";

            return await CreateAccountAsync(userId, new CreateAccountDto
            {
                AccountName = namePart,
                AccountType = accountType,
                CurrentBalance = balance,
                CurrencyCode = "VND"
            });
        }
    }
}
