using fintechtracker_backend.DTOs;

namespace fintechtracker_backend.Repositories
{
    public interface IAccountRepository
    {
        Task<IEnumerable<AccountDto>> GetUserAccountsAsync(int userId);
        Task<AccountDto?> GetAccountByIdAsync(int accountId, int userId);
        Task<AccountDto> CreateAccountAsync(int userId, CreateAccountDto dto);
        Task<AccountDto> EnsureDefaultAccountAsync(int userId);
        Task<AccountDto?> TryCreateAccountFromChatAsync(int userId, string messageText);
    }
}