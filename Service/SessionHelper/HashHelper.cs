
using System.Security.Cryptography;
using System.Text;

namespace MiApp.Services.Service.SessionHelper
{
    public static class HashHelper
    {
        public static string Sha256(string input)
        {
            using var sha = SHA256.Create();
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(bytes); // .NET 6+
        }
        public static string Hash(string authUserId, string code)
        {
            using var sha = SHA256.Create();
            var raw = Encoding.UTF8.GetBytes($"EMAIL-OTP|{authUserId}|{code}");
            return Convert.ToHexString(sha.ComputeHash(raw));
        }
    }
}
