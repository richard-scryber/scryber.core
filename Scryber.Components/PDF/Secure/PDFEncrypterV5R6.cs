using System;
using Scryber.PDF.Native;

namespace Scryber.PDF.Secure
{
    /// <summary>
    /// The AES-256 standard security handler of PDF 2.0 (ISO 32000-2, 7.6.4): version 5, revision 6, with the AESV3 crypt filter
    /// for both strings and streams.
    /// </summary>
    internal class PDFEncrypterV5R6 : PDFEncryter
    {
        internal const int Version5 = 5;
        internal const int Revision6 = 6;
        internal const string CryptFilterName = "StdCF";

        private byte[] _ownerEncryptedKey;
        private byte[] _userEncryptedKey;
        private byte[] _perms;

        /// <summary>
        /// The file key, encrypted with the owner password hash (/OE)
        /// </summary>
        internal byte[] OwnerEncryptedKey { get { return _ownerEncryptedKey; } }

        /// <summary>
        /// The file key, encrypted with the user password hash (/UE)
        /// </summary>
        internal byte[] UserEncryptedKey { get { return _userEncryptedKey; } }

        /// <summary>
        /// The permissions, encrypted with the file key (/Perms)
        /// </summary>
        internal byte[] Perms { get { return _perms; } }

        internal PDFEncrypterV5R6(byte[] O, byte[] U, byte[] OE, byte[] UE, byte[] perms, byte[] fileKey, PermissionFlags protection)
            : base(Version5, Revision6, PDFEncrypterV5R6Factory.FileKeyLength, O, U, fileKey, protection)
        {
            _ownerEncryptedKey = OE;
            _userEncryptedKey = UE;
            _perms = perms;
        }

        /// <summary>
        /// Every string and stream is encrypted with the file key itself - unlike RC4 there is no key for each object
        /// </summary>
        internal override IStreamFilter CreateEncryptionFilter(int objectnum, int objectgen)
        {
            return new PDFAESV3Filter(this.KeyStem);
        }

        /// <summary>
        /// The 16 byte IV, then the data padded to whole 16 byte blocks (a whole extra block when it is already whole blocks)
        /// </summary>
        internal override long GetEncryptedLength(long plainLength)
        {
            return AESManaged.BlockSize + ((plainLength / AESManaged.BlockSize) + 1) * AESManaged.BlockSize;
        }

        /// <summary>
        /// Revision 6 is PDF 2.0, and was Adobe extension level 8 of PDF 1.7 before that - which is what Acrobat X and later write.
        /// A %PDF-1.7 header with the extension is read more widely than a %PDF-2.0 header.
        /// </summary>
        internal override Version MinimumPDFVersion
        {
            get { return new Version(1, 7); }
        }

        internal override int AdobeExtensionLevel
        {
            get { return 8; }
        }

        internal override PDFObjectRef WriteTo(PDFWriter writer)
        {
            PDFObjectRef oref = writer.BeginObject("StandardEncryption");
            writer.BeginDictionary();
            writer.WriteDictionaryNameEntry("Filter", "Standard");
            writer.WriteDictionaryNumberEntry("V", this.EncryptionVersion);
            writer.WriteDictionaryNumberEntry("R", this.EncryptionRevision);
            writer.WriteDictionaryNumberEntry("Length", this.EncryptionKeySizeBytes * 8);

            //the crypt filter, used for strings and streams
            writer.BeginDictionaryEntry("CF");
            writer.BeginDictionary();
            writer.BeginDictionaryEntry(CryptFilterName);
            writer.BeginDictionary();
            writer.WriteDictionaryNameEntry("AuthEvent", "DocOpen");
            writer.WriteDictionaryNameEntry("CFM", "AESV3");
            writer.WriteDictionaryNumberEntry("Length", this.EncryptionKeySizeBytes);
            writer.EndDictionary();
            writer.EndDictionaryEntry();
            writer.EndDictionary();
            writer.EndDictionaryEntry();
            writer.WriteDictionaryNameEntry("StmF", CryptFilterName);
            writer.WriteDictionaryNameEntry("StrF", CryptFilterName);

            WriteHexEntry(writer, "O", this.OwnerHash);
            WriteHexEntry(writer, "U", this.UserHash);
            WriteHexEntry(writer, "OE", this.OwnerEncryptedKey);
            WriteHexEntry(writer, "UE", this.UserEncryptedKey);
            writer.WriteDictionaryNumberEntry("P", (int)this.ProtectionFlags);
            WriteHexEntry(writer, "Perms", this.Perms);

            writer.EndDictionary();
            writer.EndObject();
            return oref;
        }

        private static void WriteHexEntry(PDFWriter writer, string name, byte[] value)
        {
            writer.BeginDictionaryEntry(name);
            writer.WriteStringHex(value);
            writer.EndDictionaryEntry();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (null != _ownerEncryptedKey)
                    Array.Clear(_ownerEncryptedKey, 0, _ownerEncryptedKey.Length);
                if (null != _userEncryptedKey)
                    Array.Clear(_userEncryptedKey, 0, _userEncryptedKey.Length);
                if (null != _perms)
                    Array.Clear(_perms, 0, _perms.Length);
            }
            base.Dispose(disposing);
        }
    }
}
