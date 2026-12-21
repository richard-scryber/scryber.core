using System;
using System.Security.Cryptography;

namespace Scryber.PDF.Secure
{
    /// <summary>
    /// The AES operations the PDF standard security handler needs. Uses the platform AES where it is supported,
    /// and <see cref="AESManaged"/> in browser WebAssembly, where System.Security.Cryptography.Aes throws PlatformNotSupportedException.
    /// </summary>
    public static class AESCipher
    {
        /// <summary>
        /// Returns true if the managed AES is used, rather than the platform one. True in the browser only.
        /// </summary>
        public static bool UsesManagedAES { get; } = OperatingSystem.IsBrowser();

        /// <summary>
        /// Encrypts the data with AES in CBC mode. If pkcs7Padding is false the data must be a whole number of 16 byte blocks.
        /// </summary>
        public static byte[] EncryptCBC(byte[] key, byte[] iv, byte[] data, bool pkcs7Padding)
        {
            if (UsesManagedAES)
                return AESManaged.EncryptCBC(key, iv, data, pkcs7Padding);

            using (var aes = CreatePlatformAES(key))
                return aes.EncryptCbc(data, iv, pkcs7Padding ? PaddingMode.PKCS7 : PaddingMode.None);
        }

        /// <summary>
        /// Decrypts AES CBC data. If pkcs7Padding is true the padding is checked and removed.
        /// </summary>
        public static byte[] DecryptCBC(byte[] key, byte[] iv, byte[] data, bool pkcs7Padding)
        {
            if (UsesManagedAES)
                return AESManaged.DecryptCBC(key, iv, data, pkcs7Padding);

            using (var aes = CreatePlatformAES(key))
                return aes.DecryptCbc(data, iv, pkcs7Padding ? PaddingMode.PKCS7 : PaddingMode.None);
        }

        /// <summary>
        /// Encrypts whole 16 byte blocks with AES in ECB mode, without padding.
        /// </summary>
        public static byte[] EncryptECB(byte[] key, byte[] data)
        {
            if (UsesManagedAES)
                return AESManaged.EncryptECB(key, data);

            using (var aes = CreatePlatformAES(key))
                return aes.EncryptEcb(data, PaddingMode.None);
        }

        /// <summary>
        /// Decrypts whole 16 byte blocks of AES ECB data, without padding.
        /// </summary>
        public static byte[] DecryptECB(byte[] key, byte[] data)
        {
            if (UsesManagedAES)
                return AESManaged.DecryptECB(key, data);

            using (var aes = CreatePlatformAES(key))
                return aes.DecryptEcb(data, PaddingMode.None);
        }

        /// <summary>
        /// Fills a new array with cryptographically strong random bytes (the browser's crypto.getRandomValues in WebAssembly).
        /// </summary>
        public static byte[] RandomBytes(int count)
        {
            return RandomNumberGenerator.GetBytes(count);
        }

        private static Aes CreatePlatformAES(byte[] key)
        {
            if (null == key)
                throw new ArgumentNullException(nameof(key));
            if (key.Length != 16 && key.Length != 32)
                throw new ArgumentOutOfRangeException(nameof(key), "The AES key must be 16 or 32 bytes (128 or 256 bits), not " + key.Length);

            var aes = Aes.Create();
            aes.Key = key;
            return aes;
        }
    }
}
