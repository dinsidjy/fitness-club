using System;
using System.Security.Cryptography;

namespace FitnessClub
{
    public static class Security
    {
        public static string CreateSalt()
        {
            byte[] salt = new byte[16];
            using (var rng = RandomNumberGenerator.Create())
                rng.GetBytes(salt);
            return Convert.ToBase64String(salt);
        }

        public static string HashPassword(string password, string salt)
        {
            byte[] saltBytes = Convert.FromBase64String(salt);
            using (var derive = new Rfc2898DeriveBytes(password, saltBytes, 120000))
                return Convert.ToBase64String(derive.GetBytes(32));
        }

        public static bool VerifyPassword(string password, string salt, string hash)
        {
            if (string.IsNullOrWhiteSpace(salt) || string.IsNullOrWhiteSpace(hash))
                return false;
            return SlowEquals(HashPassword(password, salt), hash);
        }

        private static bool SlowEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            byte[] x = Convert.FromBase64String(a);
            byte[] y = Convert.FromBase64String(b);
            if (x.Length != y.Length) return false;
            int diff = 0;
            for (int i = 0; i < x.Length; i++) diff |= x[i] ^ y[i];
            return diff == 0;
        }
    }
}
