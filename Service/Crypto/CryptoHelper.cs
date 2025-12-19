using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.IO;
using System.Threading.Tasks;

namespace MiApp.Services.Service.Crypto
{
    // =======================================================
    // DTO
    // =======================================================
    public class CryptoResult
    {
        public bool Success { get; set; }
        public string? Message { get; set; }
        public string? Value { get; set; }
        public string? Error { get; set; }
    }


    // =======================================================
    // INTERFAZ
    // =======================================================
    public interface ICryptoHelper
    {
        Task<CryptoResult> EncryptNewAsync(string plainText, string password);
        Task<CryptoResult> DecryptNewAsync(string cipherText, string password);

        Task<CryptoResult> EncryptOldAsync(string plainText);
        Task<CryptoResult> DecryptOldAsync(string cipherText);

        Task<CryptoResult> EncryptAutoAsync(string plainText, string password);
        Task<CryptoResult> DecryptAutoAsync(string cipherText, string password);

        // Diagnóstico: intenta variantes OLD para identificar el formato exacto
        Task<CryptoResult> DecryptOldTryVariantsAsync(string cipherText);
    }


    // =======================================================
    // IMPLEMENTACIÓN (corregida)
    // =======================================================
    public class CryptoHelper : ICryptoHelper
    {
        private const int HASH_SIZE = 32;
        private readonly byte[] OLD_SALT = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 0 };
        private const string OLD_PASSWORD = "1234567890!";

        private const int PBKDF2_ITER = 600000;
        private const int KEY_SIZE = 32;
        private const int IV_SIZE = 16;



        // =====================================================================
        // OLD EXACTO (VB.NET) - CORRECCIÓN: incluye pdb.GetBytes(16) extra
        // =====================================================================
        public async Task<CryptoResult> EncryptOldAsync(string plainText)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var data = Encoding.UTF8.GetBytes(plainText + "| Bob; Eve;: Perform");

                    using var aes = CreateAesOldExact(OLD_PASSWORD, OLD_SALT); // usa exacto
                    aes.GenerateIV();

                    var hash = ComputeHash(data, 0, data.Length);

                    // msg = hash + plaintext
                    var msg = new byte[HASH_SIZE + data.Length];
                    Buffer.BlockCopy(hash, 0, msg, 0, HASH_SIZE);
                    Buffer.BlockCopy(data, 0, msg, HASH_SIZE, data.Length);

                    var encryptor = aes.CreateEncryptor();
                    var encBytes = encryptor.TransformFinalBlock(msg, 0, msg.Length);

                    // prepend IV
                    var result = new byte[aes.IV.Length + encBytes.Length];
                    Buffer.BlockCopy(aes.IV, 0, result, 0, aes.IV.Length);
                    Buffer.BlockCopy(encBytes, 0, result, aes.IV.Length, encBytes.Length);

                    return new CryptoResult
                    {
                        Success = true,
                        Message = "Encriptado correctamente con modelo OLD (EXACTO).",
                        Value = Convert.ToBase64String(result)
                    };
                }
                catch (Exception ex)
                {
                    return new CryptoResult
                    {
                        Success = false,
                        Message = "Error al encriptar con modelo OLD.",
                        Error = ex.Message
                    };
                }
            });
        }



        public async Task<CryptoResult> DecryptOldAsync(string cipherText)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var encrypted = Convert.FromBase64String(cipherText);

                    using var aes = CreateAesOldExact(OLD_PASSWORD, OLD_SALT); // usa exacto

                    var iv = new byte[aes.BlockSize / 8];
                    Buffer.BlockCopy(encrypted, 0, iv, 0, iv.Length);
                    aes.IV = iv;

                    var decBytes = aes.CreateDecryptor()
                        .TransformFinalBlock(encrypted, iv.Length, encrypted.Length - iv.Length);

                    var storedHash = new byte[HASH_SIZE];
                    Buffer.BlockCopy(decBytes, 0, storedHash, 0, HASH_SIZE);

                    var plainBytes = new byte[decBytes.Length - HASH_SIZE];
                    Buffer.BlockCopy(decBytes, HASH_SIZE, plainBytes, 0, plainBytes.Length);

                    var calcHash = ComputeHash(plainBytes, 0, plainBytes.Length);

                    // VALIDACIÓN HASH EXACTA
                    if (!CompareBytes(storedHash, calcHash))
                        throw new CryptographicException("Message hash incorrect.");

                    var s = Encoding.UTF8.GetString(plainBytes);
                    var final = s.Split('|')[0];

                    return new CryptoResult
                    {
                        Success = true,
                        Message = "Desencriptado correctamente con modelo OLD (EXACTO).",
                        Value = final
                    };
                }
                catch (Exception ex)
                {
                    return new CryptoResult
                    {
                        Success = false,
                        Message = "Error al desencriptar con modelo OLD.",
                        Error = ex.Message
                    };
                }
            });
        }


        // =====================================================================
        // CREATE Aes EXACT (REPLICA VB)  <-- FIX: call pdb.GetBytes(16) before Key
        // =====================================================================
        private Aes CreateAesOldExact(string password, byte[] salt)
        {
            if (password == null) throw new ArgumentNullException(nameof(password));
            if (salt == null) throw new ArgumentNullException(nameof(salt));
            if (password.Length < 8) throw new ArgumentException("Password must be at least 8 characters.", nameof(password));
            if (salt.Length < 8) throw new ArgumentException("Salt must be at least 8 bytes.", nameof(salt));

#pragma warning disable SYSLIB0021 // PasswordDeriveBytes is obsolete but required for exact legacy compatibility
            var pdb = new PasswordDeriveBytes(password, salt, "SHA512", 129);
#pragma warning restore SYSLIB0021

            // IMPORTANT: the VB code calls GetBytes(16) first and discards it
            var discard = pdb.GetBytes(16);

            var aes = Aes.Create();
            aes.Mode = CipherMode.CBC;
            // Now get the real key (AES.KeySize/8 bytes)
            aes.Key = pdb.GetBytes(aes.KeySize / 8);

            return aes;
        }

        private byte[] ComputeHash(byte[] data, int offset, int count)
        {
            using var sha = SHA256.Create();
            return sha.ComputeHash(data, offset, count);
        }

        private bool CompareBytes(byte[] a, byte[] b)
        {
            if (a == null || b == null) return false;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }


        // =====================================================================
        // NEW (PBKDF2 seguro)
        // =====================================================================
        public async Task<CryptoResult> EncryptNewAsync(string plainText, string password)
        {
            try
            {
                var salt = GenerateRandom(16);
                var key = DeriveKey(password, salt);
                var iv = GenerateRandom(IV_SIZE);
                var data = Encoding.UTF8.GetBytes(plainText);

                using var aes = Aes.Create();
                aes.Key = key;
                aes.IV = iv;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;

                using var ms = new MemoryStream();
                using var cs = new CryptoStream(ms, aes.CreateEncryptor(), CryptoStreamMode.Write);

                await cs.WriteAsync(data, 0, data.Length);
                await cs.FlushAsync();
                cs.Close();

                var encrypted = ms.ToArray();

                return new CryptoResult
                {
                    Success = true,
                    Message = "Encriptado correctamente con modelo NEW.",
                    Value = Convert.ToBase64String(Combine(salt, iv, encrypted))
                };
            }
            catch (Exception ex)
            {
                return new CryptoResult { Success = false, Message = "Error NEW encrypt.", Error = ex.Message };
            }
        }



        public async Task<CryptoResult> DecryptNewAsync(string cipherText, string password)
        {
            try
            {
                var raw = Convert.FromBase64String(cipherText);
                var salt = raw.Take(16).ToArray();
                var iv = raw.Skip(16).Take(IV_SIZE).ToArray();
                var encrypted = raw.Skip(16 + IV_SIZE).ToArray();

                var key = DeriveKey(password, salt);

                using var aes = Aes.Create();
                aes.Key = key;
                aes.IV = iv;
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;

                using var ms = new MemoryStream();
                using var cs = new CryptoStream(ms, aes.CreateDecryptor(), CryptoStreamMode.Write);

                await cs.WriteAsync(encrypted, 0, encrypted.Length);
                await cs.FlushAsync();
                cs.Close();

                return new CryptoResult
                {
                    Success = true,
                    Message = "Desencriptado correctamente con modelo NEW.",
                    Value = Encoding.UTF8.GetString(ms.ToArray())
                };
            }
            catch (Exception ex)
            {
                return new CryptoResult { Success = false, Message = "Error NEW decrypt.", Error = ex.Message };
            }
        }



        // =====================================================================
        // AUTO
        // =====================================================================
        public async Task<CryptoResult> EncryptAutoAsync(string plainText, string password)
            => await EncryptNewAsync(plainText, password);


        public async Task<CryptoResult> DecryptAutoAsync(string cipherText, string password)
        {
            try
            {
                // si no es base64 → OLD
                byte[] raw;
                try { raw = Convert.FromBase64String(cipherText); }
                catch { return await DecryptOldAsync(cipherText); }

                // si no cumple tamaño → OLD
                if (raw.Length < (16 + IV_SIZE))
                    return await DecryptOldAsync(cipherText);

                // probar NEW
                var r = await DecryptNewAsync(cipherText, password);
                if (r.Success) return r;

                // fallback OLD
                return await DecryptOldAsync(cipherText);
            }
            catch (Exception ex)
            {
                return new CryptoResult { Success = false, Message = "Error auto-decrypt", Error = ex.Message };
            }
        }



        // =====================================================================
        // TRY VARIANTS (DIAGNÓSTICO)
        // Intenta DecryptOld con dos variantes:
        //  - Variant A: exacto (calls GetBytes(16) first)
        //  - Variant B: without discard call
        // Retorna primera que desencripte correctamente.
        // =====================================================================
        public async Task<CryptoResult> DecryptOldTryVariantsAsync(string cipherText)
        {
            return await Task.Run(() =>
            {
                // Variante A: exacto (usando CreateAesOldExact)
                var rA = DecryptOldAsync_Internal(cipherText, useExact: true).Result;
                if (rA.Success) { rA.Message = "Variant A (exact) succeeded"; return rA; }

                // Variante B: without initial GetBytes(16)
                var rB = DecryptOldAsync_Internal(cipherText, useExact: false).Result;
                if (rB.Success) { rB.Message = "Variant B (no discard) succeeded"; return rB; }

                // neither
                return new CryptoResult
                {
                    Success = false,
                    Message = "No variant could decrypt the ciphertext.",
                    Error = $"A: {rA.Error}; B: {rB.Error}"
                };
            });
        }

        // Internal helper used by diagnostic variants
        private async Task<CryptoResult> DecryptOldAsync_Internal(string cipherText, bool useExact)
        {
            return await Task.Run(() =>
            {
                try
                {
                    var encrypted = Convert.FromBase64String(cipherText);

                    Aes aes;
                    if (useExact)
                    {
                        aes = CreateAesOldExact(OLD_PASSWORD, OLD_SALT);
                    }
                    else
                    {
                        // variant without the initial discard call
#pragma warning disable SYSLIB0021
                        var pdb = new PasswordDeriveBytes(OLD_PASSWORD, OLD_SALT, "SHA512", 129);
#pragma warning restore SYSLIB0021
                        aes = Aes.Create();
                        aes.Mode = CipherMode.CBC;
                        aes.Key = pdb.GetBytes(aes.KeySize / 8);
                    }

                    var iv = new byte[aes.BlockSize / 8];
                    Buffer.BlockCopy(encrypted, 0, iv, 0, iv.Length);
                    aes.IV = iv;

                    var decBytes = aes.CreateDecryptor()
                        .TransformFinalBlock(encrypted, iv.Length, encrypted.Length - iv.Length);

                    var storedHash = new byte[HASH_SIZE];
                    Buffer.BlockCopy(decBytes, 0, storedHash, 0, HASH_SIZE);

                    var plainBytes = new byte[decBytes.Length - HASH_SIZE];
                    Buffer.BlockCopy(decBytes, HASH_SIZE, plainBytes, 0, plainBytes.Length);

                    var calcHash = ComputeHash(plainBytes, 0, plainBytes.Length);

                    if (!CompareBytes(storedHash, calcHash))
                        throw new CryptographicException("Message hash incorrect.");

                    var s = Encoding.UTF8.GetString(plainBytes);
                    var final = s.Split('|')[0];

                    return new CryptoResult { Success = true, Message = "OK", Value = final };
                }
                catch (Exception ex)
                {
                    return new CryptoResult { Success = false, Message = "Variant failed", Error = ex.Message };
                }
            });
        }



        // =====================================================================
        // HELPERS NEW
        // =====================================================================
        private static byte[] DeriveKey(string password, byte[] salt)
        {
            using var pbkdf2 = new Rfc2898DeriveBytes(password, salt, PBKDF2_ITER, HashAlgorithmName.SHA256);
            return pbkdf2.GetBytes(KEY_SIZE);
        }

        private static byte[] GenerateRandom(int length)
        {
            var b = new byte[length];
            RandomNumberGenerator.Fill(b);
            return b;
        }

        private static byte[] Combine(params byte[][] arrays)
        {
            var total = arrays.Sum(a => a.Length);
            var result = new byte[total];

            int offset = 0;
            foreach (var arr in arrays)
            {
                Buffer.BlockCopy(arr, 0, result, offset, arr.Length);
                offset += arr.Length;
            }
            return result;
        }
    }
}
