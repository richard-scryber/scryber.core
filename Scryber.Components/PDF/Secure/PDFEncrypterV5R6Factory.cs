using System;
using System.Security.Cryptography;
using System.Text;
using Scryber.Logging;

namespace Scryber.PDF.Secure
{
    /// <summary>
    /// Creates the AES-256 standard security handler of PDF 2.0 (ISO 32000-2, 7.6.4): version 5, revision 6.
    /// </summary>
    /// <remarks>
    /// One random 32 byte file key encrypts every string and stream. The key is stored twice, wrapped by
    /// a hash of the user password (/UE) and of the owner password (/OE), with /U and /O holding the hashes
    /// the reader checks a password against, and /Perms holding the permissions encrypted with the file key.
    /// </remarks>
    internal class PDFEncrypterV5R6Factory : PDFEncrypterFactory
    {
        internal const int FileKeyLength = 32;
        internal const int SaltLength = 8;
        internal const int HashLength = 32;
        internal const int MaxPasswordBytes = 127;

        /// <summary>
        /// U and O are the 32 byte hash, then the 8 byte validation salt, then the 8 byte key salt
        /// </summary>
        internal const int UOLength = HashLength + SaltLength + SaltLength;

        private static readonly byte[] ZeroIV = new byte[AESManaged.BlockSize];

        internal PDFEncrypterV5R6Factory()
            : base(5, 6, FileKeyLength)
        {
        }

        //
        // password preparation
        //

        /// <summary>
        /// Revision 6 passwords are Unicode: SASLprep (RFC 4013) normalised, as UTF-8, and at most 127 bytes.
        /// </summary>
        protected override byte[] PreparePassword(char[] chars)
        {
            var prepared = PrepareR6Password(chars, out bool normalised);

            if (!normalised && null != this.Log && this.Log.ShouldLog(TraceLevel.Warning))
                this.Log.Add(TraceLevel.Warning, "Encryption", "The document password has characters outside ASCII, and they could not be normalised on this platform (browser WebAssembly), so they are used exactly as given. A reader may need the password typed with the same characters.");

            return prepared;
        }

        /// <summary>
        /// Applies the SASLprep mapping and normalisation to the password and returns its UTF-8 bytes, truncated to 127.
        /// The normalised flag is false only when the password has non-ASCII characters and the platform cannot normalise them.
        /// </summary>
        internal static byte[] PrepareR6Password(char[] chars, out bool normalised)
        {
            normalised = true;
            if (null == chars || chars.Length == 0)
                return Array.Empty<byte>();

            bool ascii = true;
            var mapped = new StringBuilder(chars.Length);
            foreach (char c in chars)
            {
                if (c >= 0x80)
                    ascii = false;

                if (IsMappedToNothing(c))
                    continue;
                else if (IsNonAsciiSpace(c))
                    mapped.Append(' ');
                else
                    mapped.Append(c);
            }

            string value = mapped.ToString();
            mapped.Clear();

            if (!ascii)
            {
                if (OperatingSystem.IsBrowser())
                    normalised = false;
                else
                {
                    try
                    {
                        value = value.Normalize(NormalizationForm.FormKC);
                    }
                    catch (PlatformNotSupportedException)
                    {
                        normalised = false;
                    }
                }
            }

            byte[] all = Encoding.UTF8.GetBytes(value);
            if (all.Length <= MaxPasswordBytes)
                return all;

            byte[] truncated = new byte[MaxPasswordBytes];
            Buffer.BlockCopy(all, 0, truncated, 0, MaxPasswordBytes);
            Array.Clear(all, 0, all.Length);
            return truncated;
        }

        /// <summary>
        /// RFC 3454 table B.1 - characters that SASLprep removes
        /// </summary>
        private static bool IsMappedToNothing(char c)
        {
            return c == '­' || c == '͏' || c == '᠆' || (c >= '᠋' && c <= '᠍')
                || (c >= '​' && c <= '‍') || c == '⁠' || (c >= '︀' && c <= '️') || c == '﻿';
        }

        /// <summary>
        /// RFC 3454 table C.1.2 - spaces that SASLprep maps to the ASCII space
        /// </summary>
        private static bool IsNonAsciiSpace(char c)
        {
            return c == ' ' || c == ' ' || (c >= ' ' && c <= '​') || c == ' '
                || c == ' ' || c == '　';
        }

        //
        // encrypter creation
        //

        protected override PDFEncryter InitEncrypter(byte[] ownerpassword, byte[] userpassword, PDFDocumentID documentid, PermissionFlags protection)
        {
            byte[] fileKey = AESCipher.RandomBytes(FileKeyLength);
            byte[] userSalts = AESCipher.RandomBytes(SaltLength * 2);
            byte[] ownerSalts = AESCipher.RandomBytes(SaltLength * 2);
            byte[] permsRandom = AESCipher.RandomBytes(4);

            try
            {
                var values = ComputeValues(ownerpassword, userpassword, fileKey, userSalts, ownerSalts, permsRandom, protection, true);
                return new PDFEncrypterV5R6(values.O, values.U, values.OE, values.UE, values.Perms, fileKey, protection);
            }
            finally
            {
                Array.Clear(userSalts, 0, userSalts.Length);
                Array.Clear(ownerSalts, 0, ownerSalts.Length);
                Array.Clear(permsRandom, 0, permsRandom.Length);
            }
        }

        internal struct R6Values
        {
            public byte[] U;
            public byte[] UE;
            public byte[] O;
            public byte[] OE;
            public byte[] Perms;
        }

        /// <summary>
        /// Computes the /U, /UE, /O, /OE and /Perms values (ISO 32000-2 algorithms 8, 9 and 10) from prepared passwords,
        /// the file key, and the random salts (8 validation then 8 key salt bytes, for each of the user and owner) and Perms bytes.
        /// </summary>
        internal static R6Values ComputeValues(byte[] owner, byte[] user, byte[] fileKey, byte[] userSalts, byte[] ownerSalts, byte[] permsRandom, PermissionFlags protection, bool encryptMetadata)
        {
            if (null == fileKey || fileKey.Length != FileKeyLength)
                throw new ArgumentOutOfRangeException(nameof(fileKey), "The file key must be " + FileKeyLength + " bytes");
            if (null == userSalts || userSalts.Length != SaltLength * 2)
                throw new ArgumentOutOfRangeException(nameof(userSalts));
            if (null == ownerSalts || ownerSalts.Length != SaltLength * 2)
                throw new ArgumentOutOfRangeException(nameof(ownerSalts));
            if (null == permsRandom || permsRandom.Length != 4)
                throw new ArgumentOutOfRangeException(nameof(permsRandom));

            user = user ?? Array.Empty<byte>();
            owner = owner ?? Array.Empty<byte>();

            var result = new R6Values();

            //Algorithm 8 - U and UE
            byte[] userValidationSalt = Slice(userSalts, 0, SaltLength);
            byte[] userKeySalt = Slice(userSalts, SaltLength, SaltLength);

            result.U = Concat(ComputeHash(user, userValidationSalt, null), userValidationSalt, userKeySalt);
            byte[] userIntermediate = ComputeHash(user, userKeySalt, null);
            result.UE = AESCipher.EncryptCBC(userIntermediate, ZeroIV, fileKey, false);
            Array.Clear(userIntermediate, 0, userIntermediate.Length);

            //Algorithm 9 - O and OE, both use the whole 48 byte U
            byte[] ownerValidationSalt = Slice(ownerSalts, 0, SaltLength);
            byte[] ownerKeySalt = Slice(ownerSalts, SaltLength, SaltLength);

            result.O = Concat(ComputeHash(owner, ownerValidationSalt, result.U), ownerValidationSalt, ownerKeySalt);
            byte[] ownerIntermediate = ComputeHash(owner, ownerKeySalt, result.U);
            result.OE = AESCipher.EncryptCBC(ownerIntermediate, ZeroIV, fileKey, false);
            Array.Clear(ownerIntermediate, 0, ownerIntermediate.Length);

            //Algorithm 10 - Perms
            result.Perms = AESCipher.EncryptECB(fileKey, GetPermsBlock(protection, encryptMetadata, permsRandom));

            return result;
        }

        /// <summary>
        /// The 16 bytes that are encrypted into /Perms - P as 64 bits low byte first, T or F for EncryptMetadata, 'adb' and 4 random bytes
        /// </summary>
        internal static byte[] GetPermsBlock(PermissionFlags protection, bool encryptMetadata, byte[] permsRandom)
        {
            int p = (int)protection;
            byte[] block = new byte[16];
            block[0] = (byte)p;
            block[1] = (byte)(p >> 8);
            block[2] = (byte)(p >> 16);
            block[3] = (byte)(p >> 24);
            block[4] = block[5] = block[6] = block[7] = 0xFF;
            block[8] = (byte)(encryptMetadata ? 'T' : 'F');
            block[9] = (byte)'a';
            block[10] = (byte)'d';
            block[11] = (byte)'b';
            Buffer.BlockCopy(permsRandom, 0, block, 12, 4);
            return block;
        }

        /// <summary>
        /// The revision 6 password hash - ISO 32000-2 algorithm 2.B. The userKey is the 48 byte /U when hashing
        /// the owner password, and null for the user password.
        /// </summary>
        internal static byte[] ComputeHash(byte[] password, byte[] salt, byte[] userKey)
        {
            password = password ?? Array.Empty<byte>();
            userKey = userKey ?? Array.Empty<byte>();

            byte[] k = SHA256.HashData(Concat(password, salt, userKey));
            byte[] e = null;

            int round = 0;
            while (round < 64 || e[e.Length - 1] > round - 32)
            {
                //a) K1 is 64 repetitions of password + K + userKey
                int partLength = password.Length + k.Length + userKey.Length;
                byte[] k1 = new byte[partLength * 64];
                for (int i = 0; i < 64; i++)
                {
                    int offset = i * partLength;
                    Buffer.BlockCopy(password, 0, k1, offset, password.Length);
                    Buffer.BlockCopy(k, 0, k1, offset + password.Length, k.Length);
                    Buffer.BlockCopy(userKey, 0, k1, offset + password.Length + k.Length, userKey.Length);
                }

                //b) AES-128 CBC, no padding, key and IV from K
                e = AESCipher.EncryptCBC(Slice(k, 0, 16), Slice(k, 16, 16), k1, false);
                Array.Clear(k1, 0, k1.Length);

                //c) the first 16 bytes of E as a big-endian number, mod 3 - and as 256 mod 3 is 1, that is the sum of the bytes mod 3
                int sum = 0;
                for (int i = 0; i < 16; i++)
                    sum += e[i];

                //d) the next K
                Array.Clear(k, 0, k.Length);
                switch (sum % 3)
                {
                    case 0:
                        k = SHA256.HashData(e);
                        break;
                    case 1:
                        k = SHA384.HashData(e);
                        break;
                    default:
                        k = SHA512.HashData(e);
                        break;
                }

                round++;
            }

            Array.Clear(e, 0, e.Length);
            byte[] hash = Slice(k, 0, HashLength);
            Array.Clear(k, 0, k.Length);
            return hash;
        }

        //
        // reading - checking a password and recovering the file key (ISO 32000-2 algorithms 2.A, 11, 12 and 13)
        //

        /// <summary>
        /// Returns the file key if the prepared password is the user password, otherwise null.
        /// </summary>
        internal static byte[] AuthenticateUser(byte[] password, byte[] U, byte[] UE)
        {
            AssertUO(U, nameof(U));
            if (!FixedTimeEquals(ComputeHash(password, Slice(U, HashLength, SaltLength), null), Slice(U, 0, HashLength)))
                return null;

            byte[] intermediate = ComputeHash(password, Slice(U, HashLength + SaltLength, SaltLength), null);
            return AESCipher.DecryptCBC(intermediate, ZeroIV, UE, false);
        }

        /// <summary>
        /// Returns the file key if the prepared password is the owner password, otherwise null.
        /// </summary>
        internal static byte[] AuthenticateOwner(byte[] password, byte[] O, byte[] OE, byte[] U)
        {
            AssertUO(O, nameof(O));
            AssertUO(U, nameof(U));
            if (!FixedTimeEquals(ComputeHash(password, Slice(O, HashLength, SaltLength), U), Slice(O, 0, HashLength)))
                return null;

            byte[] intermediate = ComputeHash(password, Slice(O, HashLength + SaltLength, SaltLength), U);
            return AESCipher.DecryptCBC(intermediate, ZeroIV, OE, false);
        }

        /// <summary>
        /// Decrypts /Perms with the file key and returns true if it is valid and matches P (algorithm 13).
        /// </summary>
        internal static bool CheckPerms(byte[] fileKey, byte[] perms, PermissionFlags protection, out bool encryptMetadata)
        {
            byte[] block = AESCipher.DecryptECB(fileKey, perms);
            encryptMetadata = block[8] == (byte)'T';

            if (block[9] != (byte)'a' || block[10] != (byte)'d' || block[11] != (byte)'b')
                return false;

            int p = block[0] | (block[1] << 8) | (block[2] << 16) | (block[3] << 24);
            return p == (int)protection;
        }

        //
        // support
        //

        private static void AssertUO(byte[] value, string name)
        {
            if (null == value || value.Length < UOLength)
                throw new PDFSecurityException("The /" + name + " entry of a revision 6 security handler must be at least " + UOLength + " bytes");
        }

        private static bool FixedTimeEquals(byte[] one, byte[] two)
        {
            return CryptographicOperations.FixedTimeEquals(one, two);
        }

        private static byte[] Slice(byte[] data, int offset, int length)
        {
            byte[] part = new byte[length];
            Buffer.BlockCopy(data, offset, part, 0, length);
            return part;
        }

        private static byte[] Concat(params byte[][] parts)
        {
            int total = 0;
            foreach (var part in parts)
                total += part.Length;

            byte[] all = new byte[total];
            int offset = 0;
            foreach (var part in parts)
            {
                Buffer.BlockCopy(part, 0, all, offset, part.Length);
                offset += part.Length;
            }
            return all;
        }
    }
}
