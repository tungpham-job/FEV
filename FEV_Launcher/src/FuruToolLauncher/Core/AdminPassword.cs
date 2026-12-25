using System.Security.Cryptography;

namespace FuruToolLauncher.Core;

/// <summary>Mật khẩu admin dùng chung, chỉ lưu dạng băm PBKDF2.</summary>
public static class AdminPassword
{
    // Danh mục được chép đến mọi máy, nên ai cũng đọc được chuỗi băm; mật khẩu ngắn sẽ dễ bị dò
    public const int MinLength = 8;

    private const string Algorithm = "PBKDF2-SHA256";
    private const int Iterations = 600_000;
    private const int HashBytes = 32;

    public static AdminDoc Create(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        return new AdminDoc
        {
            Algorithm = Algorithm,
            Iterations = Iterations,
            Salt = Convert.ToBase64String(salt),
            Hash = Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes)),
        };
    }

    public static bool IsSet(AdminDoc? admin) => !string.IsNullOrEmpty(admin?.Hash);

    public static bool Verify(string password, AdminDoc admin)
    {
        if (admin.Algorithm != Algorithm || admin.Iterations is < 1 or > 10_000_000) return false;
        try
        {
            byte[] salt = Convert.FromBase64String(admin.Salt ?? "");
            byte[] expected = Convert.FromBase64String(admin.Hash ?? "");
            if (expected.Length != HashBytes) return false;
            byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, admin.Iterations, HashAlgorithmName.SHA256, HashBytes);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
