using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace TCPMS.Api.Services;

public sealed class PayoutAccountProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("TCPMS.MerchantPayoutAccount.v1");

    public string Protect(string value) => _protector.Protect(value);

    public string Unprotect(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        try
        {
            return _protector.Unprotect(value);
        }
        catch (CryptographicException)
        {
            return string.Empty;
        }
    }
}
