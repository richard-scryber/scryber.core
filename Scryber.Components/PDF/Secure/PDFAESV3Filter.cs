using System;

namespace Scryber.PDF.Secure
{
    /// <summary>
    /// The AESV3 crypt filter: AES-256 in CBC mode with PKCS#7 padding, and a new random 16 byte
    /// initialisation vector written in front of every string and stream.
    /// </summary>
    internal class PDFAESV3Filter : IStreamFilter
    {
        private readonly byte[] _key;

        public string FilterName
        {
            get { return "AESV3"; }
            set { ; }
        }

        internal PDFAESV3Filter(byte[] fileKey)
        {
            if (null == fileKey || fileKey.Length != PDFEncrypterV5R6Factory.FileKeyLength)
                throw new ArgumentOutOfRangeException(nameof(fileKey), "The AESV3 file key must be " + PDFEncrypterV5R6Factory.FileKeyLength + " bytes");
            _key = fileKey;
        }

        public void FilterStream(System.IO.Stream read, System.IO.Stream write)
        {
            byte[] all = new byte[(int)(read.Length - read.Position)];
            read.ReadExactly(all, 0, all.Length);
            all = FilterStream(all);
            write.Write(all, 0, all.Length);
        }

        public byte[] FilterStream(byte[] orig)
        {
            byte[] iv = AESCipher.RandomBytes(AESManaged.BlockSize);
            byte[] encrypted = AESCipher.EncryptCBC(_key, iv, orig ?? Array.Empty<byte>(), true);

            byte[] all = new byte[iv.Length + encrypted.Length];
            Buffer.BlockCopy(iv, 0, all, 0, iv.Length);
            Buffer.BlockCopy(encrypted, 0, all, iv.Length, encrypted.Length);
            return all;
        }

        /// <summary>
        /// Reverses FilterStream - reads the IV from the front, then decrypts and removes the padding
        /// </summary>
        internal byte[] Decrypt(byte[] data)
        {
            if (null == data || data.Length < AESManaged.BlockSize * 2)
                throw new PDFSecurityException("AESV3 data must have at least the 16 byte initialisation vector and one block");

            byte[] iv = new byte[AESManaged.BlockSize];
            byte[] body = new byte[data.Length - iv.Length];
            Buffer.BlockCopy(data, 0, iv, 0, iv.Length);
            Buffer.BlockCopy(data, iv.Length, body, 0, body.Length);
            return AESCipher.DecryptCBC(_key, iv, body, true);
        }
    }
}
