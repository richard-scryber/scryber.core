using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.IO;
using Scryber.PDF.Native;
using Scryber.Components;
using Scryber.Logging;

namespace Scryber.PDF.Secure
{
    /// <summary>
    /// Extends the PDF Writer to encrypt all the object streams and any strings using the provided PDFEncrypter
    /// </summary>
    /// <remarks>The PDFSecureDocument will instantiate this class for writing the document.</remarks>
    
    internal sealed class PDFSecureWriter14 : Scryber.PDF.PDFWriter14
    {

        #region private class PDFObjectEncryptionStream
        /// <summary>
        /// Encapsulates the data about a PDFObject for encryption
        /// </summary>
        private class PDFObjectEncryptionStream
        {
            /// <summary>
            /// Gets the object reference for this encryption stream
            /// </summary>
            public PDFObjectRef ObjectRef { get; private set; }

            /// <summary>
            /// Returns true if this object reference's stream is being written to, or we are writing to the general info.
            /// </summary>
            public bool InsideStream { get; set; }

            /// <summary>
            /// Gets or sets the encrypter for this object
            /// </summary>
            public IStreamFilter Encrypter { get; set; }

            /// <summary>
            /// Returns true if this instance has an encrypter
            /// </summary>
            public bool HasEncrypter
            {
                get { return null != Encrypter; }
            }

            /// <summary>
            /// The depth of dictionaries in the object data - 1 is the object's own dictionary
            /// </summary>
            public int DictionaryDepth { get; set; }

            /// <summary>
            /// True while the value of the object's own /Length entry (the stream length) is being written
            /// </summary>
            public bool WritingStreamLength { get; set; }

            public PDFObjectEncryptionStream(PDFObjectRef oref)
            {
                if (null == oref)
                    throw new ArgumentNullException("oref");
                this.ObjectRef = oref;
            }
        }

        #endregion

        #region ivars

        private PDFEncryter _security;
        private PerformanceMonitor _monitor;
        private PDFObjectRef _encryptionobject;
        private Stack<PDFObjectEncryptionStream> _encrypters;
        private bool _writingEncryptionDictionary;
        private PDFObjectRef _existingEncryptionObject;

        #endregion

        //
        // properties
        //

        #region internal PDFEncryter Security {get;}

        /// <summary>
        /// Gets the encrypter associated with this secure writer
        /// </summary>
        internal PDFEncryter Security
        {
            get { return _security; }
        }

        #endregion

        #region private PDFObjectEncryptionStream AssertEncrypterStream {get;}

        /// <summary>
        /// Gets the current encrypter stream data (checking that there is one and throwing an exception if not)
        /// </summary>
        private PDFObjectEncryptionStream AssertEncrypterStream
        {
            get
            {
                if (_encrypters.Count == 0)
                    throw new IndexOutOfRangeException();
                return _encrypters.Peek();
            }
        }

        #endregion

        //
        // .ctor
        //

        #region internal PDFSecureWriter14(Stream stream, PDFTraceLog log, PDFEncryter security)

        /// <summary>
        /// Creates a new PDFSecureWriter14 that will write to the provded stream and encrypt output using the PDFEncrypter (cannot be null).
        /// </summary>
        /// <param name="stream">The stream to ultimately write the data to.</param>
        /// <param name="log">The log to write messages to.</param>
        /// <param name="security">The PDFEncrypter to use.</param>
        internal PDFSecureWriter14(Stream stream, TraceLog log, PerformanceMonitor monitor, PDFEncryter security)
            : base(stream, 0, log, GetVersion(DefaultVersion, security))
        {
            if (null == security)
                throw new ArgumentNullException("security");
            _security = security;
            _monitor = monitor;
            _encrypters = new Stack<PDFObjectEncryptionStream>();
        }

        #endregion

        #region internal PDFSecureWriter14(Stream stream, int generation, PDFTraceLog log, PDFEncryter security)

        /// <summary>
        /// Creates a new PDFSecureWriter14 that will write to the provded stream and encrypt output using the PDFEncrypter (cannot be null).
        /// </summary>
        /// <param name="stream">The stream to ultimately write the data to.</param>
        /// <param name="generation">The current generation of the PDF docucment.</param>
        /// <param name="log">The log to write messages to.</param>
        /// <param name="security">The PDFEncrypter to use.</param>
        internal PDFSecureWriter14(Stream stream, int generation, TraceLog log, PerformanceMonitor monitor, Version vers, PDFEncryter security)
            : base(stream, generation, log, GetVersion(vers, security))
        {
            if (null == security)
                throw new ArgumentNullException("security");
            _security = security;
            _monitor = monitor;
            _encrypters = new Stack<PDFObjectEncryptionStream>();
        }

        #endregion


        //
        // overrides
        //

        #region private static Version GetVersion(Version requested, PDFEncryter security)

        /// <summary>
        /// Returns the requested PDF version, raised to the minimum the security handler needs
        /// </summary>
        private static Version GetVersion(Version requested, PDFEncryter security)
        {
            if (null == security)
                throw new ArgumentNullException("security");

            Version min = security.MinimumPDFVersion;
            if (null == requested)
                return min ?? DefaultVersion;
            else if (null != min && min > requested)
                return min;
            else
                return requested;
        }

        #endregion

        #region protected override void ValidateExistingFile(PDFFile orig)

        /// <summary>
        /// A secure writer can only update a file it encrypted itself (the appended trace log) - the update is encrypted with
        /// the same key and keeps the file's encryption dictionary. Any other encrypted file is an error (the engine does not
        /// read encrypted files), and so is an unencrypted one, because encryption covers the whole file.
        /// </summary>
        protected override void ValidateExistingFile(PDFFile orig)
        {
            if (!orig.IsEncrypted)
                throw new PDFSecurityException("A password or restrictions cannot be added to an update of an existing PDF file that is not encrypted, as encryption applies to the whole file.");

            var encryptRef = orig.DocumentTrailer["Encrypt"] as PDFObjectRef;
            if (null == encryptRef || !IsOwnEncryption(orig, encryptRef))
                throw new PDFSecurityException("The existing PDF file being added to is encrypted (password protected), and the engine cannot read or update encrypted PDF files. Use a copy of the file without a password.");

            _existingEncryptionObject = encryptRef;
        }

        /// <summary>
        /// Returns true if the file's encryption dictionary was written by this writer's encrypter (same handler, and the same /U and /O values)
        /// </summary>
        private bool IsOwnEncryption(PDFFile orig, PDFObjectRef encryptRef)
        {
            var dict = orig.GetContent(encryptRef) as PDFDictionary;
            if (null == dict)
                return false;

            if (!(dict["V"] is PDFNumber v) || v.Value != this.Security.EncryptionVersion)
                return false;
            if (!(dict["R"] is PDFNumber r) || r.Value != this.Security.EncryptionRevision)
                return false;

            return SameBytes(dict["U"] as PDFString, this.Security.UserHash) && SameBytes(dict["O"] as PDFString, this.Security.OwnerHash);
        }

        private static bool SameBytes(PDFString value, byte[] expected)
        {
            if (null == value || null == value.Value || null == expected)
                return false;

            //strings are read with one character for each byte
            byte[] actual = System.Text.Encoding.Latin1.GetBytes(value.Value);
            return System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(actual, expected);
        }

        #endregion

        #region public override void WriteCatalogExtensions()

        /// <summary>
        /// Declares the Adobe extension level the security handler needs (AES-256 is ADBE level 8 of PDF 1.7)
        /// </summary>
        public override bool WriteCatalogExtensions()
        {
            bool written = base.WriteCatalogExtensions();

            int level = this.Security.AdobeExtensionLevel;
            if (level > 0)
            {
                this.BeginDictionaryEntry("Extensions");
                this.BeginDictionary();
                this.BeginDictionaryEntry("ADBE");
                this.BeginDictionary();
                this.WriteDictionaryNameEntry("BaseVersion", "1.7");
                this.WriteDictionaryNumberEntry("ExtensionLevel", level);
                this.EndDictionary();
                this.EndDictionaryEntry();
                this.EndDictionary();
                this.EndDictionaryEntry();
                written = true;
            }
            return written;
        }

        #endregion

        #region BeginObject(string name)

        /// <summary>
        /// Overrides the default implementation to push state of encryption data onto a stack before returning the base implementations object
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public override PDFObjectRef BeginObject(string name)
        {
            PDFObjectRef oref = base.BeginObject(name);
            PDFObjectEncryptionStream enc = new PDFObjectEncryptionStream(oref);
            _encrypters.Push(enc);
            return oref;
        }

        /// <summary>
        /// Overrides the default implementation to push the encryption state for the reserved object, as BeginObject does
        /// </summary>
        public override void BeginReservedObject(PDFObjectRef reserved)
        {
            base.BeginReservedObject(reserved);
            PDFObjectEncryptionStream enc = new PDFObjectEncryptionStream(reserved);
            _encrypters.Push(enc);
        }

        #endregion

        #region EndObject()

        /// <summary>
        /// Overrides the default implementation to pop the encryption data state from the stack
        /// </summary>
        public override void EndObject()
        {
            _encrypters.Pop();
            base.EndObject();
        }

        #endregion

        #region BeginStream(PDFObjectRef onobject, IStreamFilter[] filters) + EndStream()

        /// <summary>
        /// Overrides the default implementation to record that we are inside a stream 
        /// (we don't encrypt data when we are inside a stream, we encrypt the whole stream at the end).
        /// </summary>
        /// <param name="onobject"></param>
        /// <param name="filters"></param>
        public override void BeginStream(Native.PDFObjectRef onobject, IStreamFilter[] filters)
        {
            AssertEncrypterStream.InsideStream = true;
            base.BeginStream(onobject, filters);
        }

        /// <summary>
        /// Overrides the default implementation to record that we are no longer inside a stream
        /// </summary>
        /// <returns></returns>
        public override long EndStream()
        {
            AssertEncrypterStream.InsideStream = false;
            return base.EndStream();
        }

        #endregion

        #region public override void Close(PDFDocumentID documentid)

        /// <summary>
        /// Overides the default implementaton to output the Encryption object before calling the base method
        /// </summary>
        /// <param name="documentid"></param>
        /// <remarks>A reference to the written encrypt object is held so that it can be output on the trailer dictionary later on</remarks>
        public override void CloseDocument(PDFDocumentID documentid)
        {
            PDFObjectRef enc;
            if (null != _existingEncryptionObject)
            {
                //an update to a file this encrypter wrote keeps the file's own encryption dictionary
                enc = _existingEncryptionObject;
            }
            else
            {
                //the encryption dictionary has its own /Length (the key length), and is not encrypted
                _writingEncryptionDictionary = true;
                try
                {
                    enc = this.Security.WriteTo(this);
                }
                finally
                {
                    _writingEncryptionDictionary = false;
                }
            }
            _encryptionobject = enc;
            base.CloseDocument(documentid);
        }

        #endregion

        #region protected override void WriteIndirectStreamData(IIndirectObject pfo)

        /// <summary>
        /// Overrides the default implementation to encrypt the data, then write it to the underlying stream
        /// </summary>
        /// <param name="pfo"></param>
        protected override void WriteIndirectStreamData(IPDFIndirectObject pfo)
        {
            if(this.TraceLog.ShouldLog(TraceLevel.Debug))
                this.TraceLog.Begin(TraceLevel.Debug, "Secure Writer", "Encrypting stream for object '" + pfo.Number + " " + pfo.Generation + "'");
            using (var mon = this._monitor.Record(PerformanceMonitorType.Encrypting_Streams, pfo.ToString()))
            {
                byte[] unencrypted = pfo.Stream.GetStreamData();
                IStreamFilter enc = CreateEncryptionFilter(pfo.Number, pfo.Generation);
                byte[] encrypted = enc.FilterStream(unencrypted);

                if (this.TraceLog.ShouldLog(TraceLevel.Debug))
                    this.TraceLog.Add(TraceLevel.Debug, "Encryption", "Encrypted stream from original " + unencrypted.Length + "bytes, now writing " + encrypted.Length + " encypted data bytes");

                this.BaseStream.Write(Constants.StartStream);
                this.BaseStream.Write(encrypted);
                this.BaseStream.Write(Constants.EndStream);
            }
            if (this.TraceLog.ShouldLog(TraceLevel.Debug))
                this.TraceLog.End(TraceLevel.Debug, "Secure Writer", "Encrypting stream for object '" + pfo.Number + " " + pfo.Generation + "'");
            else if (this.TraceLog.ShouldLog(TraceLevel.Verbose))
                this.TraceLog.Add(TraceLevel.Verbose, "Encryption", "Encrypted the stream data for " + pfo.ToString());
        }

        #endregion

        #region protected override void WriteTrailerDictionary(PDFDocumentID documentid)

        /// <summary>
        /// Overrides the base implementation to write the Encrypt reference to the trailer dictionary.
        /// </summary>
        /// <param name="documentid"></param>
        /// <remarks>The reference comes from the Close method which should have already been called</remarks>
        protected override void WriteTrailerDictionaryEntries(PDFDocumentID documentid)
        {
            base.WriteTrailerDictionaryEntries(documentid);

            //Append the encrypt entry in the document trailer
            if (null != _encryptionobject)
                this.WriteDictionaryObjectRefEntry("Encrypt", _encryptionobject);
        }

        #endregion


        #region stream lengths - BeginDictionary, EndDictionary, BeginDictionaryEntry, EndDictionaryEntry, WriteNumber

        //
        // Callers write a stream's /Length from the plain data. A cipher that changes the length (AES adds an IV and padding)
        // needs the encrypted length instead, so the value of the object's own /Length entry is converted as it is written.
        //

        private PDFObjectEncryptionStream CurrentObjectDictionary
        {
            get
            {
                if (_encrypters.Count == 0 || _writingEncryptionDictionary)
                    return null;
                var current = _encrypters.Peek();
                return current.InsideStream ? null : current;
            }
        }

        public override void BeginDictionary()
        {
            var current = CurrentObjectDictionary;
            if (null != current)
                current.DictionaryDepth++;
            base.BeginDictionary();
        }

        public override void EndDictionary()
        {
            var current = CurrentObjectDictionary;
            if (null != current)
                current.DictionaryDepth--;
            base.EndDictionary();
        }

        public override void BeginDictionaryEntry(string name)
        {
            var current = CurrentObjectDictionary;
            if (null != current)
                current.WritingStreamLength = current.DictionaryDepth == 1 && name == "Length";
            base.BeginDictionaryEntry(name);
        }

        public override void EndDictionaryEntry()
        {
            var current = CurrentObjectDictionary;
            if (null != current)
                current.WritingStreamLength = false;
            base.EndDictionaryEntry();
        }

        public override void WriteNumber(int value)
        {
            var current = CurrentObjectDictionary;
            if (null != current && current.WritingStreamLength)
                base.WriteNumber(this.Security.GetEncryptedLength(value));
            else
                base.WriteNumber(value);
        }

        public override void WriteNumber(long value)
        {
            var current = CurrentObjectDictionary;
            if (null != current && current.WritingStreamLength)
                base.WriteNumber(this.Security.GetEncryptedLength(value));
            else
                base.WriteNumber(value);
        }

        #endregion

        #region public override void WriteStringBytes(byte[] value)

        /// <summary>
        /// Overrides the base implementation to encrypt the bytes if they are not a part of an object stream
        /// </summary>
        public override void WriteStringBytes(byte[] value)
        {
            PDFObjectEncryptionStream encrypting = this.AssertEncrypterStream;

            if (encrypting.InsideStream == false)
            {
                if (encrypting.HasEncrypter == false)
                    encrypting.Encrypter = this.CreateEncryptionFilter(encrypting.ObjectRef);
                this.WriteStringHex(encrypting.Encrypter.FilterStream(value));
            }
            else
                //in an object stream - encrypted with the whole stream when the indirect object closes
                base.WriteStringBytes(value);
        }

        #endregion

        #region public override void WriteStringLiteral(string value, Scryber.FontEncoding encoding)


        /// <summary>
        /// Overrides the base implementation to write strings that are encrypted if they are not a part of an object stream
        /// </summary>
        /// <param name="value"></param>
        /// <param name="encoding"></param>
        public override void WriteStringLiteral(string value, Scryber.FontEncoding encoding)
        {
            PDFObjectEncryptionStream encrypting = this.AssertEncrypterStream;

            if (encrypting.InsideStream == false)
            {
                //If we are not in an object stream, then we want to encrypt the text
                if (encrypting.HasEncrypter == false)
                    encrypting.Encrypter = this.CreateEncryptionFilter(encrypting.ObjectRef);
                byte[] all = GetStringBytes(value, encoding);
                all = encrypting.Encrypter.FilterStream(all);
                this.WriteStringHex(all);
            }
            else
                //We are in an object stream so don't do any encryption now - wait until we close the indirect object
                base.WriteStringLiteral(value, encoding);
        }

#endregion

        //
        // support methods
        //

#region private byte[] GetStringBytes(string value, Scryber.FontEncoding encoding)

        /// <summary>
        /// Converts a string in the specified encoding into a byte[]
        /// </summary>
        /// <param name="value"></param>
        /// <param name="encoding"></param>
        /// <returns></returns>
        private byte[] GetStringBytes(string value, Scryber.FontEncoding encoding)
        {
            PDFEncoding enc = PDFEncoding.GetEncoding(encoding);
            byte[] all = enc.GetBytes(value);
            return all;
        }

#endregion

#region private IStreamFilter CreateEncryptionFilter(PDFObjectRef oref)

        /// <summary>
        /// Creates an IStreamFilter for Encrypting data based on the object reference.
        /// </summary>
        /// <param name="oref"></param>
        /// <returns></returns>
        private IStreamFilter CreateEncryptionFilter(PDFObjectRef oref)
        {
            return this._security.CreateEncryptionFilter(oref);
        }

#endregion

#region private IStreamFilter CreateEncryptionFilter(int number, int generation)

        /// <summary>
        /// Creates an IStreamFilter for Encrypting data based on the object number and generation number
        /// </summary>
        /// <param name="number"></param>
        /// <param name="generation"></param>
        /// <returns></returns>
        private IStreamFilter CreateEncryptionFilter(int number, int generation)
        {
            return this._security.CreateEncryptionFilter(number, generation);
        }

#endregion

#region  protected override void Dispose(bool disposing)

        /// <summary>
        /// Overrides the base implmentation to dispose of the security instance
        /// </summary>
        /// <param name="disposing"></param>
        protected override void Dispose(bool disposing)
        {
            //the encrypter (and its key) belongs to the writer factory, as one save can use more than one writer
            //(the document, then the appended trace log as an update) - the factory clears it when it is disposed.
            base.Dispose(disposing);
        }

#endregion
    }


    public class PDFSecureWrite14Factory : PDFWriterFactory
    {
        private PDFEncryter _enc;

        public PDFSecureWrite14Factory(PDFEncryter enc)
            : base()
        {
            if (null == enc)
                throw new ArgumentNullException(nameof(enc));
            this._enc = enc;
        }

        protected override PDFWriter DoGetInstance(Document forDoc, Stream stream, int generation, PDFDocumentRenderOptions options, TraceLog log, PerformanceMonitor monitor)
        {
            return new PDFSecureWriter14(stream, log, monitor, this._enc);
        }

        /// <summary>
        /// Clears the encrypter's keys - the factory owns the encrypter, as every writer it creates for the document uses the same one
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing && null != _enc)
            {
                _enc.Dispose();
                _enc = null;
            }
            base.Dispose(disposing);
        }
    }
}
