using System;

namespace Scryber.PDF.Secure
{
    /// <summary>
    /// A managed implementation of the AES block cipher (FIPS 197) for 128 and 256 bit keys, with the CBC and ECB modes
    /// that the PDF standard security handler uses.
    /// </summary>
    /// <remarks>
    /// System.Security.Cryptography.Aes is not supported in browser WebAssembly, so the engine uses this class there.
    /// Everywhere else <see cref="AESCipher"/> uses the platform AES, which is hardware accelerated and constant-time.
    /// This is a table based implementation, so its timing depends on the data - it is not for use where an
    /// attacker can measure that. Same pattern as <see cref="MD5Managed"/>.
    /// </remarks>
    public static class AESManaged
    {
        /// <summary>
        /// The AES block size in bytes
        /// </summary>
        public const int BlockSize = 16;

        private static readonly byte[] SBox = new byte[256];
        private static readonly byte[] InvSBox = new byte[256];

        private static readonly uint[] Te0 = new uint[256], Te1 = new uint[256], Te2 = new uint[256], Te3 = new uint[256];
        private static readonly uint[] Td0 = new uint[256], Td1 = new uint[256], Td2 = new uint[256], Td3 = new uint[256];

        static AESManaged()
        {
            //The S-box is the multiplicative inverse in GF(2^8) followed by the affine transform (FIPS 197, 5.1.1)
            for (int x = 0; x < 256; x++)
            {
                byte inv = 0;
                if (x != 0)
                {
                    for (int y = 1; y < 256; y++)
                    {
                        if (GMul((byte)x, (byte)y) == 1)
                        {
                            inv = (byte)y;
                            break;
                        }
                    }
                }

                int s = inv ^ Rotl8(inv, 1) ^ Rotl8(inv, 2) ^ Rotl8(inv, 3) ^ Rotl8(inv, 4) ^ 0x63;
                SBox[x] = (byte)s;
                InvSBox[s] = (byte)x;
            }

            //The round tables combine SubBytes and MixColumns (and their inverses) for one byte of a column
            for (int x = 0; x < 256; x++)
            {
                byte s = SBox[x];
                uint te = ((uint)GMul(s, 2) << 24) | ((uint)s << 16) | ((uint)s << 8) | GMul(s, 3);
                Te0[x] = te;
                Te1[x] = Rotr(te, 8);
                Te2[x] = Rotr(te, 16);
                Te3[x] = Rotr(te, 24);

                byte si = InvSBox[x];
                uint td = ((uint)GMul(si, 0x0e) << 24) | ((uint)GMul(si, 0x09) << 16) | ((uint)GMul(si, 0x0d) << 8) | GMul(si, 0x0b);
                Td0[x] = td;
                Td1[x] = Rotr(td, 8);
                Td2[x] = Rotr(td, 16);
                Td3[x] = Rotr(td, 24);
            }
        }

        //
        // public modes
        //

        /// <summary>
        /// Encrypts the data with AES in CBC mode. If pkcs7Padding is false the data must be a whole number of blocks.
        /// </summary>
        public static byte[] EncryptCBC(byte[] key, byte[] iv, byte[] data, bool pkcs7Padding)
        {
            AssertIV(iv);
            if (null == data)
                throw new ArgumentNullException(nameof(data));

            byte[] input = pkcs7Padding ? AddPadding(data) : AssertWholeBlocks(data);
            uint[] rk = ExpandEncryptionKey(key, out int rounds);

            byte[] output = new byte[input.Length];
            byte[] chain = (byte[])iv.Clone();
            byte[] block = new byte[BlockSize];

            for (int offset = 0; offset < input.Length; offset += BlockSize)
            {
                for (int i = 0; i < BlockSize; i++)
                    block[i] = (byte)(input[offset + i] ^ chain[i]);

                EncryptBlock(rk, rounds, block, 0, output, offset);
                Buffer.BlockCopy(output, offset, chain, 0, BlockSize);
            }

            if (pkcs7Padding)
                Array.Clear(input, 0, input.Length);
            Array.Clear(rk, 0, rk.Length);
            Array.Clear(block, 0, block.Length);
            return output;
        }

        /// <summary>
        /// Decrypts AES CBC data. If pkcs7Padding is true the padding is checked and removed.
        /// </summary>
        public static byte[] DecryptCBC(byte[] key, byte[] iv, byte[] data, bool pkcs7Padding)
        {
            AssertIV(iv);
            AssertWholeBlocks(data);
            uint[] dk = ExpandDecryptionKey(key, out int rounds);

            byte[] output = new byte[data.Length];
            byte[] chain = (byte[])iv.Clone();

            for (int offset = 0; offset < data.Length; offset += BlockSize)
            {
                DecryptBlock(dk, rounds, data, offset, output, offset);
                for (int i = 0; i < BlockSize; i++)
                    output[offset + i] ^= chain[i];
                Buffer.BlockCopy(data, offset, chain, 0, BlockSize);
            }

            Array.Clear(dk, 0, dk.Length);
            return pkcs7Padding ? RemovePadding(output) : output;
        }

        /// <summary>
        /// Encrypts whole blocks of data with AES in ECB mode, without padding.
        /// </summary>
        public static byte[] EncryptECB(byte[] key, byte[] data)
        {
            AssertWholeBlocks(data);
            uint[] rk = ExpandEncryptionKey(key, out int rounds);
            byte[] output = new byte[data.Length];

            for (int offset = 0; offset < data.Length; offset += BlockSize)
                EncryptBlock(rk, rounds, data, offset, output, offset);

            Array.Clear(rk, 0, rk.Length);
            return output;
        }

        /// <summary>
        /// Decrypts whole blocks of AES ECB data, without padding.
        /// </summary>
        public static byte[] DecryptECB(byte[] key, byte[] data)
        {
            AssertWholeBlocks(data);
            uint[] dk = ExpandDecryptionKey(key, out int rounds);
            byte[] output = new byte[data.Length];

            for (int offset = 0; offset < data.Length; offset += BlockSize)
                DecryptBlock(dk, rounds, data, offset, output, offset);

            Array.Clear(dk, 0, dk.Length);
            return output;
        }

        //
        // key schedule (FIPS 197, 5.2)
        //

        private static uint[] ExpandEncryptionKey(byte[] key, out int rounds)
        {
            if (null == key)
                throw new ArgumentNullException(nameof(key));

            int nk;
            if (key.Length == 16)
            {
                nk = 4;
                rounds = 10;
            }
            else if (key.Length == 32)
            {
                nk = 8;
                rounds = 14;
            }
            else
                throw new ArgumentOutOfRangeException(nameof(key), "The AES key must be 16 or 32 bytes (128 or 256 bits), not " + key.Length);

            int total = 4 * (rounds + 1);
            uint[] w = new uint[total];

            for (int i = 0; i < nk; i++)
                w[i] = GetU32(key, 4 * i);

            uint rcon = 0x01;
            for (int i = nk; i < total; i++)
            {
                uint temp = w[i - 1];
                if (i % nk == 0)
                {
                    temp = SubWord((temp << 8) | (temp >> 24)) ^ (rcon << 24);
                    rcon = GMul((byte)rcon, 2);
                }
                else if (nk > 6 && i % nk == 4)
                    temp = SubWord(temp);

                w[i] = w[i - nk] ^ temp;
            }
            return w;
        }

        /// <summary>
        /// The key schedule for the equivalent inverse cipher (FIPS 197, 5.3.5) - the round keys in reverse order,
        /// with InvMixColumns applied to all but the first and last.
        /// </summary>
        private static uint[] ExpandDecryptionKey(byte[] key, out int rounds)
        {
            uint[] rk = ExpandEncryptionKey(key, out rounds);
            uint[] dk = new uint[rk.Length];

            for (int r = 0; r <= rounds; r++)
            {
                for (int c = 0; c < 4; c++)
                {
                    uint w = rk[4 * (rounds - r) + c];
                    if (r > 0 && r < rounds)
                        w = Td0[SBox[w >> 24]] ^ Td1[SBox[(w >> 16) & 0xff]] ^ Td2[SBox[(w >> 8) & 0xff]] ^ Td3[SBox[w & 0xff]];
                    dk[4 * r + c] = w;
                }
            }

            Array.Clear(rk, 0, rk.Length);
            return dk;
        }

        //
        // single block
        //

        private static void EncryptBlock(uint[] rk, int rounds, byte[] input, int inOffset, byte[] output, int outOffset)
        {
            uint s0 = GetU32(input, inOffset) ^ rk[0];
            uint s1 = GetU32(input, inOffset + 4) ^ rk[1];
            uint s2 = GetU32(input, inOffset + 8) ^ rk[2];
            uint s3 = GetU32(input, inOffset + 12) ^ rk[3];

            int k = 4;
            for (int r = 1; r < rounds; r++, k += 4)
            {
                uint t0 = Te0[s0 >> 24] ^ Te1[(s1 >> 16) & 0xff] ^ Te2[(s2 >> 8) & 0xff] ^ Te3[s3 & 0xff] ^ rk[k];
                uint t1 = Te0[s1 >> 24] ^ Te1[(s2 >> 16) & 0xff] ^ Te2[(s3 >> 8) & 0xff] ^ Te3[s0 & 0xff] ^ rk[k + 1];
                uint t2 = Te0[s2 >> 24] ^ Te1[(s3 >> 16) & 0xff] ^ Te2[(s0 >> 8) & 0xff] ^ Te3[s1 & 0xff] ^ rk[k + 2];
                uint t3 = Te0[s3 >> 24] ^ Te1[(s0 >> 16) & 0xff] ^ Te2[(s1 >> 8) & 0xff] ^ Te3[s2 & 0xff] ^ rk[k + 3];
                s0 = t0; s1 = t1; s2 = t2; s3 = t3;
            }

            //final round has no MixColumns
            PutU32(output, outOffset, Final(SBox, s0, s1, s2, s3) ^ rk[k]);
            PutU32(output, outOffset + 4, Final(SBox, s1, s2, s3, s0) ^ rk[k + 1]);
            PutU32(output, outOffset + 8, Final(SBox, s2, s3, s0, s1) ^ rk[k + 2]);
            PutU32(output, outOffset + 12, Final(SBox, s3, s0, s1, s2) ^ rk[k + 3]);
        }

        private static void DecryptBlock(uint[] dk, int rounds, byte[] input, int inOffset, byte[] output, int outOffset)
        {
            uint s0 = GetU32(input, inOffset) ^ dk[0];
            uint s1 = GetU32(input, inOffset + 4) ^ dk[1];
            uint s2 = GetU32(input, inOffset + 8) ^ dk[2];
            uint s3 = GetU32(input, inOffset + 12) ^ dk[3];

            int k = 4;
            for (int r = 1; r < rounds; r++, k += 4)
            {
                uint t0 = Td0[s0 >> 24] ^ Td1[(s3 >> 16) & 0xff] ^ Td2[(s2 >> 8) & 0xff] ^ Td3[s1 & 0xff] ^ dk[k];
                uint t1 = Td0[s1 >> 24] ^ Td1[(s0 >> 16) & 0xff] ^ Td2[(s3 >> 8) & 0xff] ^ Td3[s2 & 0xff] ^ dk[k + 1];
                uint t2 = Td0[s2 >> 24] ^ Td1[(s1 >> 16) & 0xff] ^ Td2[(s0 >> 8) & 0xff] ^ Td3[s3 & 0xff] ^ dk[k + 2];
                uint t3 = Td0[s3 >> 24] ^ Td1[(s2 >> 16) & 0xff] ^ Td2[(s1 >> 8) & 0xff] ^ Td3[s0 & 0xff] ^ dk[k + 3];
                s0 = t0; s1 = t1; s2 = t2; s3 = t3;
            }

            PutU32(output, outOffset, Final(InvSBox, s0, s3, s2, s1) ^ dk[k]);
            PutU32(output, outOffset + 4, Final(InvSBox, s1, s0, s3, s2) ^ dk[k + 1]);
            PutU32(output, outOffset + 8, Final(InvSBox, s2, s1, s0, s3) ^ dk[k + 2]);
            PutU32(output, outOffset + 12, Final(InvSBox, s3, s2, s1, s0) ^ dk[k + 3]);
        }

        private static uint Final(byte[] box, uint a, uint b, uint c, uint d)
        {
            return ((uint)box[a >> 24] << 24) | ((uint)box[(b >> 16) & 0xff] << 16) | ((uint)box[(c >> 8) & 0xff] << 8) | box[d & 0xff];
        }

        //
        // padding and checks
        //

        private static byte[] AddPadding(byte[] data)
        {
            int pad = BlockSize - (data.Length % BlockSize);
            byte[] padded = new byte[data.Length + pad];
            Buffer.BlockCopy(data, 0, padded, 0, data.Length);
            for (int i = data.Length; i < padded.Length; i++)
                padded[i] = (byte)pad;
            return padded;
        }

        private static byte[] RemovePadding(byte[] data)
        {
            if (data.Length == 0)
                throw new PDFSecurityException("The AES data is empty, so it has no padding");

            int pad = data[data.Length - 1];
            if (pad < 1 || pad > BlockSize)
                throw new PDFSecurityException("The AES padding is not valid");

            for (int i = data.Length - pad; i < data.Length; i++)
            {
                if (data[i] != pad)
                    throw new PDFSecurityException("The AES padding is not valid");
            }

            byte[] result = new byte[data.Length - pad];
            Buffer.BlockCopy(data, 0, result, 0, result.Length);
            Array.Clear(data, 0, data.Length);
            return result;
        }

        private static void AssertIV(byte[] iv)
        {
            if (null == iv)
                throw new ArgumentNullException(nameof(iv));
            if (iv.Length != BlockSize)
                throw new ArgumentOutOfRangeException(nameof(iv), "The AES initialisation vector must be " + BlockSize + " bytes, not " + iv.Length);
        }

        private static byte[] AssertWholeBlocks(byte[] data)
        {
            if (null == data)
                throw new ArgumentNullException(nameof(data));
            if (data.Length % BlockSize != 0)
                throw new ArgumentOutOfRangeException(nameof(data), "Without padding the AES data must be a whole number of " + BlockSize + " byte blocks, not " + data.Length + " bytes");
            return data;
        }

        //
        // arithmetic
        //

        private static uint SubWord(uint w)
        {
            return ((uint)SBox[w >> 24] << 24) | ((uint)SBox[(w >> 16) & 0xff] << 16) | ((uint)SBox[(w >> 8) & 0xff] << 8) | SBox[w & 0xff];
        }

        /// <summary>
        /// Multiplication in GF(2^8) with the AES polynomial x^8 + x^4 + x^3 + x + 1
        /// </summary>
        private static byte GMul(byte a, byte b)
        {
            int p = 0;
            int aa = a, bb = b;
            while (bb != 0)
            {
                if ((bb & 1) != 0)
                    p ^= aa;
                aa <<= 1;
                if ((aa & 0x100) != 0)
                    aa ^= 0x11b;
                bb >>= 1;
            }
            return (byte)p;
        }

        private static int Rotl8(int value, int shift)
        {
            return ((value << shift) | (value >> (8 - shift))) & 0xff;
        }

        private static uint Rotr(uint value, int shift)
        {
            return (value >> shift) | (value << (32 - shift));
        }

        private static uint GetU32(byte[] data, int offset)
        {
            return ((uint)data[offset] << 24) | ((uint)data[offset + 1] << 16) | ((uint)data[offset + 2] << 8) | data[offset + 3];
        }

        private static void PutU32(byte[] data, int offset, uint value)
        {
            data[offset] = (byte)(value >> 24);
            data[offset + 1] = (byte)(value >> 16);
            data[offset + 2] = (byte)(value >> 8);
            data[offset + 3] = (byte)value;
        }
    }
}
