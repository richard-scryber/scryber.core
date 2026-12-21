using System;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.PDF.Secure;

namespace Scryber.Core.UnitTests.Html
{
    /// <summary>
    /// The managed AES used by the PDF standard security handler in the browser (System.Security.Cryptography.Aes is not supported there),
    /// checked against the published FIPS 197 and SP 800-38A vectors, and against the platform AES.
    /// </summary>
    [TestClass]
    public class HtmlEncryptionAES_Tests
    {
        private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", ""));

        private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();

        //SP 800-38A appendix F - the same four plaintext blocks for every mode and key
        private const string SP80038APlain = "6bc1bee22e409f96e93d7e117393172a ae2d8a571e03ac9c9eb76fac45af8e51 30c81c46a35ce411e5fbc1191a0a52ef f69f2445df4f9b17ad2b417be66c3710";
        private const string SP80038AKey128 = "2b7e151628aed2a6abf7158809cf4f3c";
        private const string SP80038AKey256 = "603deb1015ca71be2b73aef0857d77811f352c073b6108d72d9810a30914dff4";
        private const string SP80038AIV = "000102030405060708090a0b0c0d0e0f";

        [TestMethod]
        public void EncryptionAES_01_FIPS197Vectors()
        {
            //FIPS 197 appendix C.1 (AES-128) and C.3 (AES-256)
            var plain = Bytes("00112233445566778899aabbccddeeff");
            var vectors = new[]
            {
                ("000102030405060708090a0b0c0d0e0f", "69c4e0d86a7b0430d8cdb78070b4c55a"),
                ("000102030405060708090a0b0c0d0e0f101112131415161718191a1b1c1d1e1f", "8ea2b7ca516745bfeafc49904b496089")
            };

            foreach (var (key, expected) in vectors)
            {
                var cipher = AESManaged.EncryptECB(Bytes(key), plain);
                Assert.AreEqual(expected, Hex(cipher), "Encrypting with the key " + key);
                CollectionAssert.AreEqual(plain, AESManaged.DecryptECB(Bytes(key), cipher), "Decrypting with the key " + key);
            }
        }

        [TestMethod]
        public void EncryptionAES_02_SP80038A_ECB()
        {
            //F.1.1 / F.1.2 (ECB-AES128) and F.1.5 / F.1.6 (ECB-AES256)
            var vectors = new[]
            {
                (SP80038AKey128, "3ad77bb40d7a3660a89ecaf32466ef97 f5d3d58503b9699de785895a96fdbaaf 43b1cd7f598ece23881b00e3ed030688 7b0c785e27e8ad3f8223207104725dd4"),
                (SP80038AKey256, "f3eed1bdb5d2a03c064b5a7e3db181f8 591ccb10d410ed26dc5ba74a31362870 b6ed21b99ca6f4f9f153e7b1beafed1d 23304b7a39f9f3ff067d8d8f9e24ecc7")
            };

            var plain = Bytes(SP80038APlain);
            foreach (var (key, expected) in vectors)
            {
                Assert.AreEqual(Hex(Bytes(expected)), Hex(AESManaged.EncryptECB(Bytes(key), plain)), "ECB encrypt, key " + key);
                CollectionAssert.AreEqual(plain, AESManaged.DecryptECB(Bytes(key), Bytes(expected)), "ECB decrypt, key " + key);

                //and the routed cipher, which is the platform AES on the desktop
                Assert.AreEqual(Hex(Bytes(expected)), Hex(AESCipher.EncryptECB(Bytes(key), plain)), "Routed ECB encrypt, key " + key);
            }
        }

        [TestMethod]
        public void EncryptionAES_03_SP80038A_CBC()
        {
            //F.2.1 / F.2.2 (CBC-AES128) and F.2.5 / F.2.6 (CBC-AES256)
            var vectors = new[]
            {
                (SP80038AKey128, "7649abac8119b246cee98e9b12e9197d 5086cb9b507219ee95db113a917678b2 73bed6b8e3c1743b7116e69e22229516 3ff1caa1681fac09120eca307586e1a7"),
                (SP80038AKey256, "f58c4c04d6e5f1ba779eabfb5f7bfbd6 9cfc4e967edb808d679f777bc6702c7d 39f23369a9d9bacfa530e26304231461 b2eb05e2c39be9fcda6c19078c6a9d1b")
            };

            var plain = Bytes(SP80038APlain);
            var iv = Bytes(SP80038AIV);
            foreach (var (key, expected) in vectors)
            {
                Assert.AreEqual(Hex(Bytes(expected)), Hex(AESManaged.EncryptCBC(Bytes(key), iv, plain, false)), "CBC encrypt, key " + key);
                CollectionAssert.AreEqual(plain, AESManaged.DecryptCBC(Bytes(key), iv, Bytes(expected), false), "CBC decrypt, key " + key);

                Assert.AreEqual(Hex(Bytes(expected)), Hex(AESCipher.EncryptCBC(Bytes(key), iv, plain, false)), "Routed CBC encrypt, key " + key);
            }
        }

        [TestMethod]
        public void EncryptionAES_04_MatchesThePlatformAES_RandomKeysIVsAndLengths()
        {
            //differential: managed against the platform AES, both key sizes, every length to 80 bytes then random lengths,
            //which covers the PKCS#7 padding of a whole extra block when the data is a whole number of blocks
            var random = new Random(197);
            for (int test = 0; test < 2000; test++)
            {
                var key = new byte[test % 2 == 0 ? 16 : 32];
                var iv = new byte[16];
                random.NextBytes(key);
                random.NextBytes(iv);

                int length = test < 162 ? test / 2 : random.Next(0, 5000);
                var data = new byte[length];
                random.NextBytes(data);

                using var aes = Aes.Create();
                aes.Key = key;

                var expected = aes.EncryptCbc(data, iv, PaddingMode.PKCS7);
                var actual = AESManaged.EncryptCBC(key, iv, data, true);
                CollectionAssert.AreEqual(expected, actual, "CBC with padding, test " + test + ", " + length + " bytes, " + key.Length * 8 + " bit key");
                CollectionAssert.AreEqual(data, AESManaged.DecryptCBC(key, iv, actual, true), "Managed CBC round trip, test " + test);

                var whole = data.Take(length - length % 16).ToArray();
                CollectionAssert.AreEqual(aes.EncryptEcb(whole, PaddingMode.None), AESManaged.EncryptECB(key, whole), "ECB, test " + test);
                CollectionAssert.AreEqual(aes.EncryptCbc(whole, iv, PaddingMode.None), AESManaged.EncryptCBC(key, iv, whole, false), "CBC without padding, test " + test);
            }
        }

        [TestMethod]
        public void EncryptionAES_05_ManagedDecryptsWhatThePlatformEncrypted()
        {
            var random = new Random(38);
            for (int test = 0; test < 200; test++)
            {
                var key = new byte[test % 2 == 0 ? 32 : 16];
                var iv = new byte[16];
                var data = new byte[random.Next(0, 3000)];
                random.NextBytes(key);
                random.NextBytes(iv);
                random.NextBytes(data);

                using var aes = Aes.Create();
                aes.Key = key;
                var encrypted = aes.EncryptCbc(data, iv, PaddingMode.PKCS7);

                CollectionAssert.AreEqual(data, AESManaged.DecryptCBC(key, iv, encrypted, true), "Test " + test);
            }
        }

        [TestMethod]
        public void EncryptionAES_06_BadInputIsRejected()
        {
            var key16 = new byte[16];
            var iv = new byte[16];

            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AESManaged.EncryptECB(new byte[24], new byte[16]), "AES-192 is not used by PDF, so not supported");
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AESManaged.EncryptECB(key16, new byte[15]), "ECB needs whole blocks");
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AESManaged.EncryptCBC(key16, new byte[8], new byte[16], true), "The IV is one block");
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AESManaged.EncryptCBC(key16, iv, new byte[17], false), "Unpadded CBC needs whole blocks");
            Assert.ThrowsExactly<ArgumentNullException>(() => AESManaged.EncryptCBC(null, iv, new byte[16], true));

            //decrypting with the wrong key gives padding that does not check out (with overwhelming likelihood for this fixed case)
            var encrypted = AESManaged.EncryptCBC(key16, iv, new byte[] { 1, 2, 3 }, true);
            var wrongKey = Enumerable.Repeat((byte)7, 16).ToArray();
            Assert.ThrowsExactly<PDFSecurityException>(() => AESManaged.DecryptCBC(wrongKey, iv, encrypted, true));
        }

        [TestMethod]
        public void EncryptionAES_07_RandomBytes()
        {
            var one = AESCipher.RandomBytes(32);
            var two = AESCipher.RandomBytes(32);
            Assert.AreEqual(32, one.Length);
            CollectionAssert.AreNotEqual(one, two);
            Assert.IsFalse(AESCipher.UsesManagedAES, "The platform AES is used outside the browser");
        }
    }
}
