using Models.Entities;

namespace Application.Interfaces.Services;

public interface ICredentialProtection
{
    void CheckLimit(string email);
    string Hash(User user, string password);
    bool Verify(LocalAccount? account, string password);
}
