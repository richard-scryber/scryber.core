using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Security;
using Scryber.PDF.Native;

namespace Scryber.PDF.Secure
{
    public abstract class PDFEncryter : IDisposable
    {

        private byte[] _owner;
        private byte[] _user;
        private byte[] _keystem;
        private int _vers;
        private int _rev;
        private int _keysizebytes;
        private PermissionFlags _flags;
        

        /// <summary>
        /// Gets the owner password as a secure string
        /// </summary>
        public byte[] OwnerHash
        {
            get { return _owner; }
            private set { _owner = value; }
        }

        /// <summary>
        /// Gets the client password as a secure string
        /// </summary>
        public byte[] UserHash
        {
            get { return _user; }
            private set { _user = value; }
        }


        /// <summary>
        /// Gets the key stem that can be used to build the individual object encrytpion keys
        /// </summary>
        public byte[] KeyStem
        {
            get { return _keystem; }
            private set { _keystem = value; }
        }
       
        /// <summary>
        /// Gets the encryption version that this security info will render
        /// </summary>
        public virtual int EncryptionVersion
        {
            get { return _vers; }
            private set { _vers = value; }
        }

        /// <summary>
        /// Gets the encryption revision that this security info will render.
        /// </summary>
        public virtual int EncryptionRevision
        {
            get { return _rev; }
            private set { _rev = value; }
        }

        /// <summary>
        /// Gets the size in bytes of the encryption 
        /// </summary>
        public virtual int EncryptionKeySizeBytes
        {
            get { return _keysizebytes; }
            private set { _keysizebytes = value; }
        }

        /// <summary>
        /// Gets the flags that set the permissions and restrictions that this rendered document can perform
        /// </summary>
        internal virtual PermissionFlags ProtectionFlags
        {
            get { return _flags; }
            private set { _flags = value; }
        }

        //
        // .ctor(s)
        //


        internal PDFEncryter(int version, int revision, int keysizebytes, 
                                      byte[] owner, byte[] user, byte[] keystem, 
                                      PermissionFlags protection)
        {
            this.EncryptionVersion = version;
            this.EncryptionRevision = revision;
            this.EncryptionKeySizeBytes = keysizebytes;
            this.OwnerHash = owner;
            this.UserHash = user;
            this.KeyStem = keystem;
            this.ProtectionFlags = protection;
        }


        internal abstract PDFObjectRef WriteTo(PDFWriter writer);

        internal IStreamFilter CreateEncryptionFilter(PDFObjectRef oref)
        {
            if (null == oref)
                throw new ArgumentNullException("oref");

            return CreateEncryptionFilter(oref.Number, oref.Generation);
        }

        internal abstract IStreamFilter CreateEncryptionFilter(int objectnum, int objectgen);

        /// <summary>
        /// Returns the length of a stream once it is encrypted. RC4 does not change the length, which is the default.
        /// </summary>
        internal virtual long GetEncryptedLength(long plainLength)
        {
            return plainLength;
        }

        /// <summary>
        /// The lowest PDF version that can declare this security handler, or null if any version can (the RC4 handlers)
        /// </summary>
        internal virtual Version MinimumPDFVersion
        {
            get { return null; }
        }

        /// <summary>
        /// The Adobe (ADBE) developer extension level of PDF 1.7 the security handler needs declared in the catalog, or 0 for none
        /// </summary>
        internal virtual int AdobeExtensionLevel
        {
            get { return 0; }
        }

        //
        // IDisposable
        //

        void IDisposable.Dispose()
        {
            this.Dispose();
        }

        internal void Dispose()
        {
            this.Dispose(true);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (null != this._owner)
                    Array.Clear(_owner, 0, _owner.Length);
                if (null != this._keystem)
                    Array.Clear(_keystem, 0, _keystem.Length);
                if (null != this._user)
                    Array.Clear(_user, 0, _user.Length);
            }
        }





    }
}
