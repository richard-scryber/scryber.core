using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Scryber.Components;
using System.Reflection;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.PDF;
using Scryber.PDF.Secure;

namespace Scryber.Core.UnitTests.Html
{
    /// <summary>
    /// The AES-256 (version 5, revision 6) standard security handler's key values, checked against files encrypted by qpdf 12.4.3,
    /// an independent implementation - its /U, /O, /UE, /OE and /Perms, and the file key it reports with --show-encryption-key.
    /// </summary>
    /// <remarks>The handler is internal, so the tests reach it by reflection.</remarks>
    [TestClass]
    public class HtmlEncryptionR6_Tests
    {
        //qpdf --encrypt --user-password=user --owner-password=owner --bits=256 --print=none --modify=none
        private const string Q1Key = "3526eb6eb6593c80de4d83d9d95839829408e470f65a7f0bfa8bc58eaac0b8e7";
        private const int Q1P = -3376;
        private const string Q1O = "0c7f4bb85a00491e996c255112f40ad68298ec799331481984c5438146cca6d44a4c544f44979cd5e29a5c3f99217feb";
        private const string Q1OE = "4d02fe4a2bf6bf5c63a44e30d1ccb58651268f6af66f6f046463aaa47a689f58";
        private const string Q1Perms = "32c985c288959f196391b8092e2e2e22";
        private const string Q1U = "7b034789a7dfb235f0310eae1fe4e811d48fadd22e305b34eb6be2eaed563849796cd999dd1101da4a5732d683ebee23";
        private const string Q1UE = "49691e6b392d0ad41723c5b7f0155fd9813e35537fb1e3bcf7ec46d5962b5b26";

        //qpdf --encrypt --user-password='' --owner-password='S3cret-ownér' --bits=256 --print=full --modify=form
        private const string Q2Owner = "S3cret-ownér";
        private const string Q2Key = "a07356f72a366502e110453e94c5d18b85ba1b6c2e3df60901956d76affa53fc";
        private const int Q2P = -44;
        private const string Q2O = "deb4a01dad3f720abccf23509192b4321badc2d3420fbc767a4d4ccff9814885bf2cba69307e9c708c57be4289aaa653";
        private const string Q2OE = "7b3e1afd9ab1f520187521f5977c90930ada52151824d990e55a8aea39fcff77";
        private const string Q2Perms = "bb7631cb29e2260ab6a8ee493a0e6171";
        private const string Q2U = "6c9c041cb7221f6f1511025597917ec3aed7d62475b1edb48aed2305f37bf94169180cb9c07cd2db5cbd76dcd01a7808";
        private const string Q2UE = "99dae29e133c45a28921c2d45b77a5d9c2c1380ce8b236a20832e4267ed82284";

        private static byte[] Bytes(string hex) => Convert.FromHexString(hex);
        private static string Hex(byte[] data) => null == data ? null : Convert.ToHexString(data).ToLowerInvariant();

        //
        // reflection onto the internal handler
        //

        private static readonly Type FactoryType = typeof(AESCipher).Assembly.GetType("Scryber.PDF.Secure.PDFEncrypterV5R6Factory", true);
        private static readonly Type FilterType = typeof(AESCipher).Assembly.GetType("Scryber.PDF.Secure.PDFAESV3Filter", true);

        private static object CallStatic(string name, params object[] args)
        {
            var method = FactoryType.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(method, "No method " + name);
            try
            {
                return method.Invoke(null, args);
            }
            catch (TargetInvocationException ex)
            {
                throw ex.InnerException;
            }
        }

        private static byte[] Prepare(string password)
        {
            object[] args = { password?.ToCharArray(), false };
            var method = FactoryType.GetMethod("PrepareR6Password", BindingFlags.Static | BindingFlags.NonPublic);
            var result = (byte[])method.Invoke(null, args);
            Assert.IsTrue((bool)args[1], "Normalised on the desktop");
            return result;
        }

        private static byte[] AuthenticateUser(string password, string U, string UE) => (byte[])CallStatic("AuthenticateUser", Prepare(password), Bytes(U), Bytes(UE));

        private static byte[] AuthenticateOwner(string password, string O, string OE, string U) => (byte[])CallStatic("AuthenticateOwner", Prepare(password), Bytes(O), Bytes(OE), Bytes(U));

        private static bool CheckPerms(byte[] key, string perms, int p, out bool encryptMetadata)
        {
            object[] args = { key, Bytes(perms), (PermissionFlags)p, false };
            bool valid = (bool)CallStatic("CheckPerms", args);
            encryptMetadata = (bool)args[3];
            return valid;
        }

        private static (byte[] U, byte[] UE, byte[] O, byte[] OE, byte[] Perms) Compute(string owner, string user, byte[] key, byte[] userSalts, byte[] ownerSalts, byte[] permsRandom, int p)
        {
            object values = CallStatic("ComputeValues", Prepare(owner), Prepare(user), key, userSalts, ownerSalts, permsRandom, (PermissionFlags)p, true);
            var t = values.GetType();
            byte[] F(string n) => (byte[])t.GetField(n).GetValue(values);
            return (F("U"), F("UE"), F("O"), F("OE"), F("Perms"));
        }

        //
        // tests
        //

        [TestMethod]
        public void EncryptionR6_01_QpdfFile_UserAndOwnerPasswords()
        {
            Assert.AreEqual(Q1Key, Hex(AuthenticateUser("user", Q1U, Q1UE)), "The user password gives qpdf's file key");
            Assert.AreEqual(Q1Key, Hex(AuthenticateOwner("owner", Q1O, Q1OE, Q1U)), "The owner password gives qpdf's file key");

            Assert.IsNull(AuthenticateUser("owner", Q1U, Q1UE), "The owner password is not the user password");
            Assert.IsNull(AuthenticateOwner("user", Q1O, Q1OE, Q1U), "The user password is not the owner password");
            Assert.IsNull(AuthenticateUser("User", Q1U, Q1UE), "Passwords are case sensitive");
            Assert.IsNull(AuthenticateUser("", Q1U, Q1UE), "An empty password does not open it");

            Assert.IsTrue(CheckPerms(Bytes(Q1Key), Q1Perms, Q1P, out var meta), "Perms matches P");
            Assert.IsTrue(meta, "Metadata is encrypted");
            Assert.IsFalse(CheckPerms(Bytes(Q1Key), Q1Perms, -4, out _), "Perms does not match another P");
        }

        [TestMethod]
        public void EncryptionR6_02_QpdfFile_EmptyUserAndNonAsciiOwner()
        {
            Assert.AreEqual(Q2Key, Hex(AuthenticateUser("", Q2U, Q2UE)), "No user password opens it");
            Assert.AreEqual(Q2Key, Hex(AuthenticateUser(null, Q2U, Q2UE)), "A null user password is the same as empty");
            Assert.AreEqual(Q2Key, Hex(AuthenticateOwner(Q2Owner, Q2O, Q2OE, Q2U)), "The non-ASCII owner password, as UTF-8");
            Assert.IsNull(AuthenticateOwner("S3cret-owner", Q2O, Q2OE, Q2U), "Without the accent it is a different password");

            Assert.IsTrue(CheckPerms(Bytes(Q2Key), Q2Perms, Q2P, out _));
        }

        [TestMethod]
        public void EncryptionR6_03_ReproducesQpdfValuesByteForByte()
        {
            //with qpdf's file key, salts and Perms random bytes, every value we compute must equal qpdf's
            var cases = new[]
            {
                ("owner", "user", Q1Key, Q1U, Q1UE, Q1O, Q1OE, Q1Perms, Q1P),
                (Q2Owner, "", Q2Key, Q2U, Q2UE, Q2O, Q2OE, Q2Perms, Q2P)
            };

            foreach (var (owner, user, key, U, UE, O, OE, perms, p) in cases)
            {
                byte[] userSalts = Bytes(U).Skip(32).ToArray();
                byte[] ownerSalts = Bytes(O).Skip(32).ToArray();
                byte[] permsRandom = AESCipher.DecryptECB(Bytes(key), Bytes(perms)).Skip(12).ToArray();

                var values = Compute(owner, user, Bytes(key), userSalts, ownerSalts, permsRandom, p);

                Assert.AreEqual(U, Hex(values.U), "U for owner " + owner);
                Assert.AreEqual(UE, Hex(values.UE), "UE for owner " + owner);
                Assert.AreEqual(O, Hex(values.O), "O for owner " + owner);
                Assert.AreEqual(OE, Hex(values.OE), "OE for owner " + owner);
                Assert.AreEqual(perms, Hex(values.Perms), "Perms for owner " + owner);
            }
        }

        [TestMethod]
        public void EncryptionR6_04_RandomValuesRoundTrip()
        {
            var random = new Random(32000);
            for (int test = 0; test < 10; test++)
            {
                byte[] key = AESCipher.RandomBytes(32);
                string owner = "own-" + test;
                string user = test % 3 == 0 ? "" : "usr-" + test;
                int p = test % 2 == 0 ? -4 : -3392;

                var values = Compute(owner, user, key, AESCipher.RandomBytes(16), AESCipher.RandomBytes(16), AESCipher.RandomBytes(4), p);

                Assert.AreEqual(48, values.U.Length);
                Assert.AreEqual(48, values.O.Length);
                Assert.AreEqual(32, values.UE.Length);
                Assert.AreEqual(32, values.OE.Length);
                Assert.AreEqual(16, values.Perms.Length);

                Assert.AreEqual(Hex(key), Hex(AuthenticateUser(user, Hex(values.U), Hex(values.UE))), "User, test " + test);
                Assert.AreEqual(Hex(key), Hex(AuthenticateOwner(owner, Hex(values.O), Hex(values.OE), Hex(values.U))), "Owner, test " + test);
                Assert.IsTrue(CheckPerms(key, Hex(values.Perms), p, out _), "Perms, test " + test);
            }
        }

        [TestMethod]
        public void EncryptionR6_05_PasswordPreparation()
        {
            Assert.AreEqual("", Encoding.UTF8.GetString(Prepare(null)));
            Assert.AreEqual("", Encoding.UTF8.GetString(Prepare("")));
            Assert.AreEqual("Plain ASCII 123!", Encoding.UTF8.GetString(Prepare("Plain ASCII 123!")));

            //SASLprep: non-ASCII spaces become a space, soft hyphen and zero width characters are removed, NFKC normalisation
            Assert.AreEqual("a b", Encoding.UTF8.GetString(Prepare("a b")));
            Assert.AreEqual("ab", Encoding.UTF8.GetString(Prepare("a­b​")));
            Assert.AreEqual("fi", Encoding.UTF8.GetString(Prepare("ﬁ")), "The fi ligature is NFKC normalised");
            Assert.AreEqual("café", Encoding.UTF8.GetString(Prepare("café")), "A combining accent is composed");

            //UTF-8, at most 127 bytes
            Assert.AreEqual(2, Prepare("é").Length);
            Assert.AreEqual(127, Prepare(new string('x', 200)).Length);
        }

        [TestMethod]
        public void EncryptionR6_06_AESV3Filter()
        {
            byte[] key = AESCipher.RandomBytes(32);
            var filter = (IStreamFilter)Activator.CreateInstance(FilterType, BindingFlags.NonPublic | BindingFlags.Instance, null, new object[] { key }, null);
            var decrypt = FilterType.GetMethod("Decrypt", BindingFlags.NonPublic | BindingFlags.Instance);

            foreach (int length in new[] { 0, 1, 15, 16, 17, 1000 })
            {
                byte[] data = Enumerable.Range(0, length).Select(i => (byte)i).ToArray();
                byte[] one = filter.FilterStream(data);
                byte[] two = filter.FilterStream(data);

                Assert.AreEqual(16 + (length / 16 + 1) * 16, one.Length, "The IV, then the data padded to whole blocks, length " + length);
                Assert.AreNotEqual(Hex(one.Take(16).ToArray()), Hex(two.Take(16).ToArray()), "A new IV each time, length " + length);
                CollectionAssert.AreEqual(data, (byte[])decrypt.Invoke(filter, new object[] { one }), "Round trip, length " + length);

                //and the IV + body is plain AES-256-CBC, as any reader will decrypt it
                CollectionAssert.AreEqual(data, AESCipher.DecryptCBC(key, one.Take(16).ToArray(), one.Skip(16).ToArray(), true));
            }
        }

        [TestMethod]
        public void EncryptionR6_07_RenderedDocument_OpensAndDecrypts()
        {
            const string content = "AES-256 encrypted content";
            var html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Secret title</title></head><body><p>" + content + "</p></body></html>";

            foreach (var user in new[] { "user-pw", "" })
            {
                byte[] pdf;
                using (var doc = Document.ParseDocument(new StringReader(html), ParseSourceType.DynamicContent))
                using (var ms = new MemoryStream())
                {
                    doc.RenderOptions.Compression = OutputCompressionType.None;
                    doc.RenderOptions.Permissions.Type = SecurityType.Standard256BitAES;
                    doc.RenderOptions.Permissions.AllowCopying = false;
                    doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("owner-pw", user);
                    doc.SaveAsPDF(ms);
                    pdf = ms.ToArray();
                }

                var text = Encoding.Latin1.GetString(pdf);
                StringAssert.StartsWith(text, "%PDF-1.7", "AES-256 needs PDF 1.7 with the Adobe extension");
                StringAssert.Matches(text, new Regex(@"/Type\s*/Catalog\s*/Extensions\s*<<\s*/ADBE\s*<<\s*/BaseVersion\s*/1\.7\s*/ExtensionLevel\s+8\s*>>\s*>>"), "The catalog declares Adobe extension level 8");
                Assert.IsFalse(text.Contains(content), "The content is not in the file as plain text");
                Assert.IsFalse(text.Contains("Secret title"), "The title string is not in the file as plain text");

                var body = Regex.Match(text, @"<<\s*/Filter\s*/Standard(?<body>.*?)>>\s*endobj", RegexOptions.Singleline).Groups["body"].Value;
                string Hex(string name) => Regex.Match(body, "/" + name + @"\s*<([0-9A-Fa-f]+)>").Groups[1].Value.ToLowerInvariant();
                int Number(string name) => int.Parse(Regex.Match(body, "/" + name + @"\s+(-?\d+)").Groups[1].Value);

                Assert.AreEqual(5, Number("V"));
                Assert.AreEqual(6, Number("R"));
                StringAssert.Contains(body, "/CFM /AESV3");

                var key = AuthenticateUser(user, Hex("U"), Hex("UE"));
                Assert.IsNotNull(key, "The user password '" + user + "' opens it");
                CollectionAssert.AreEqual(key, AuthenticateOwner("owner-pw", Hex("O"), Hex("OE"), Hex("U")), "The owner password gives the same key");
                Assert.IsTrue(CheckPerms(key, Hex("Perms"), Number("P"), out _), "Perms matches P");
                Assert.AreEqual(0, Number("P") & 16, "Copying is not allowed");

                //decrypt every stream, the page content must be in one of them
                bool found = false;
                int streams = 0;
                foreach (Match stream in Regex.Matches(text, @"/Length\s+(?<len>\d+)[^>]*>>\s*stream\r?\n", RegexOptions.Singleline))
                {
                    //the length is the encrypted length - the IV and whole padded blocks - and endstream follows it
                    int length = int.Parse(stream.Groups["len"].Value);
                    int start = stream.Index + stream.Length;
                    Assert.AreEqual(0, length % 16, "An AES stream is whole blocks");
                    StringAssert.StartsWith(text.Substring(start + length).TrimStart(), "endstream", "The /Length is the encrypted length");
                    streams++;

                    var data = pdf.Skip(start).Take(length).ToArray();
                    var plain = Encoding.Latin1.GetString(AESCipher.DecryptCBC(key, data.Take(16).ToArray(), data.Skip(16).ToArray(), true));
                    if (plain.Contains("(" + content + ")") || plain.Contains("<" + Convert.ToHexString(Encoding.ASCII.GetBytes(content)) + ">"))
                        found = true;
                }
                Assert.IsTrue(streams > 0, "The document has streams");
                Assert.IsTrue(found, "The page content decrypts with the file key");
            }
        }

        [TestMethod]
        public void EncryptionR6_08_RC4StaysPDF14WithoutExtensions()
        {
            var html = "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>RC4</p></body></html>";
            foreach (var type in new[] { SecurityType.Standard128Bit, SecurityType.Standard40Bit })
            {
                using (var doc = Document.ParseDocument(new StringReader(html), ParseSourceType.DynamicContent))
                using (var ms = new MemoryStream())
                {
                    doc.RenderOptions.Permissions.Type = type;
                    doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("owner-pw", "user-pw");
                    doc.SaveAsPDF(ms);

                    var text = Encoding.Latin1.GetString(ms.ToArray());
                    StringAssert.StartsWith(text, "%PDF-1.4", type.ToString());
                    Assert.IsFalse(text.Contains("/Extensions"), type + " has no extensions");
                    Assert.IsFalse(text.Contains("/AESV3"), type + " is RC4");
                }
            }
        }

        private static string Render(string html, Action<Document> configure)
        {
            using (var doc = Document.ParseDocument(new StringReader(html), ParseSourceType.DynamicContent))
            using (var ms = new MemoryStream())
            {
                configure?.Invoke(doc);
                doc.SaveAsPDF(ms);
                return Encoding.Latin1.GetString(ms.ToArray());
            }
        }

        private static string EncryptDictionary(string text)
        {
            var match = Regex.Match(text, @"<<\s*/Filter\s*/Standard(?<body>.*?)>>\s*endobj", RegexOptions.Singleline);
            Assert.IsTrue(match.Success, "The document is encrypted");
            return match.Groups["body"].Value;
        }

        [TestMethod]
        public void EncryptionR6_09_AES256IsTheDefaultWithAPassword()
        {
            var text = Render("<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Default</p></body></html>",
                doc => doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("owner-pw", "user-pw"));

            StringAssert.StartsWith(text, "%PDF-1.7");
            var body = EncryptDictionary(text);
            StringAssert.Contains(body, "/V 5");
            StringAssert.Contains(body, "/R 6");
            StringAssert.Contains(body, "/CFM /AESV3");

            Assert.AreEqual(SecurityType.Standard256BitAES, new PDFDocumentPermissions().Type, "A new permissions object is AES-256");
        }

        [TestMethod]
        public void EncryptionR6_10_PrintEncryptionMetaValues()
        {
            var cases = new[]
            {
                ("256bit", "/R 6"), ("aes256", "/R 6"), ("AES-256", "/R 6"),
                ("128bit", "/R 3"), ("40bit", "/R 2"),
                ("rubbish", "/R 6") //an unknown value is a warning, and keeps the default
            };

            foreach (var (value, revision) in cases)
            {
                var html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><meta name='print-encryption' content='" + value + "' /></head><body><p>Meta</p></body></html>";
                var text = Render(html, doc => doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("owner-pw", "user-pw"));
                StringAssert.Contains(EncryptDictionary(text), revision, "print-encryption " + value);
            }
        }

        [TestMethod]
        public void EncryptionR6_11_RestrictionsOnly_RandomOwnerPassword()
        {
            //no password provider, only restrictions - in Lax mode a random owner password is used, and the file opens without one
            var html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><meta name='print-restrictions' content='printing' /></head><body><p>Restricted</p></body></html>";

            var keys = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; i < 2; i++)
            {
                var text = Render(html, doc => doc.ConformanceMode = ParserConformanceMode.Lax);
                var body = EncryptDictionary(text);
                string Hex(string name) => Regex.Match(body, "/" + name + @"\s*<([0-9A-Fa-f]+)>").Groups[1].Value.ToLowerInvariant();

                StringAssert.Contains(body, "/R 6", "Restrictions alone are AES-256 too");
                var key = AuthenticateUser("", Hex("U"), Hex("UE"));
                Assert.IsNotNull(key, "Opens without a password");
                Assert.IsNull(AuthenticateOwner("", Hex("O"), Hex("OE"), Hex("U")), "The owner password is not empty");
                keys.Add(Hex("O"));
            }
            Assert.AreEqual(2, keys.Count, "Each document has its own random owner password and salts");
        }

        [TestMethod]
        public void EncryptionR6_12_AnyCharactersInAnAES256Password()
        {
            var text = Render("<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Unicode</p></body></html>",
                doc => doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("владелец", "пароль"));

            var body = EncryptDictionary(text);
            string Hex(string name) => Regex.Match(body, "/" + name + @"\s*<([0-9A-Fa-f]+)>").Groups[1].Value.ToLowerInvariant();

            Assert.IsNotNull(AuthenticateUser("пароль", Hex("U"), Hex("UE")), "The Cyrillic user password opens it");
            Assert.IsNotNull(AuthenticateOwner("владелец", Hex("O"), Hex("OE"), Hex("U")), "The Cyrillic owner password opens it");
            Assert.IsFalse(text.Contains("пароль"), "The password is not in the file");
        }

        [TestMethod]
        public void EncryptionR6_13_AppendedTraceLog_IsEncryptedWithTheSameKey()
        {
            var html = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Logged</title></head><body><p>Encrypted with log</p></body></html>";

            foreach (var type in new[] { SecurityType.Standard256BitAES, SecurityType.Standard128Bit })
            {
                var text = Render(html, doc =>
                {
                    doc.AppendTraceLog = true;
                    doc.RenderOptions.Compression = OutputCompressionType.None;
                    doc.RenderOptions.Permissions.Type = type;
                    doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("owner-pw", "user-pw");
                });

                //one encryption dictionary, and both the original and the update's trailer point to it
                Assert.AreEqual(1, Regex.Matches(text, @"/Filter\s*/Standard").Count, type + ": one encryption dictionary");
                var encrypts = Regex.Matches(text, @"/Encrypt\s+(\d+ \d+) R").Select(m => m.Groups[1].Value).ToArray();
                Assert.AreEqual(2, encrypts.Length, type + ": two trailers");
                Assert.AreEqual(encrypts[0], encrypts[1], type + ": the update keeps the original encryption");
                Assert.AreEqual(2, Regex.Matches(text, @"startxref").Count, type + ": the log is an update");

                //the last trailer's size is one more than the highest object number
                int maxObject = Regex.Matches(text, @"(?m)^(\d+) 0 obj").Select(m => int.Parse(m.Groups[1].Value)).Max();
                var sizes = Regex.Matches(text, @"/Size\s+(\d+)").Select(m => int.Parse(m.Groups[1].Value)).ToArray();
                Assert.AreEqual(maxObject + 1, sizes[sizes.Length - 1], type + ": trailer /Size");

                if (type == SecurityType.Standard256BitAES)
                {
                    var body = EncryptDictionary(text);
                    string Hex(string name) => Regex.Match(body, "/" + name + @"\s*<([0-9A-Fa-f]+)>").Groups[1].Value.ToLowerInvariant();
                    var key = AuthenticateUser("user-pw", Hex("U"), Hex("UE"));
                    Assert.IsNotNull(key, "The user password still opens it");

                    //every stream, including the log pages, is whole AES blocks and decrypts with the one key
                    var pdf = Encoding.Latin1.GetBytes(text);
                    int streams = 0;
                    foreach (Match stream in Regex.Matches(text, @"/Length\s+(?<len>\d+)[^>]*>>\s*stream\r?\n", RegexOptions.Singleline))
                    {
                        int length = int.Parse(stream.Groups["len"].Value);
                        var data = pdf.Skip(stream.Index + stream.Length).Take(length).ToArray();
                        AESCipher.DecryptCBC(key, data.Take(16).ToArray(), data.Skip(16).ToArray(), true);
                        streams++;
                    }
                    Assert.IsTrue(streams > 2, "The document and the log pages have streams");
                }
            }
        }

        private static Exception RenderWithPrepended(byte[] existing, Action<Document> configure)
        {
            using (var source = new MemoryStream(existing))
            using (var doc = Document.ParseDocument(new StringReader("<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Added</p></body></html>"), ParseSourceType.DynamicContent))
            using (var ms = new MemoryStream())
            {
                doc.PrependedFile = Scryber.PDF.Native.PDFFile.Load(source, new Scryber.Logging.DoNothingTraceLog(TraceRecordLevel.Off));
                configure?.Invoke(doc);
                try
                {
                    doc.SaveAsPDF(ms);
                    return null;
                }
                catch (Exception ex)
                {
                    return ex;
                }
            }
        }

        private static string AllMessages(Exception ex)
        {
            var sb = new StringBuilder();
            for (var e = ex; null != e; e = e.InnerException)
                sb.Append(e.Message).Append(" | ");
            return sb.ToString();
        }

        [TestMethod]
        public void EncryptionR6_14_EncryptedOrMixedUpdates_AreClearErrors()
        {
            var plain = Encoding.Latin1.GetBytes(Render("<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Plain</p></body></html>", null));
            var encrypted = Encoding.Latin1.GetBytes(Render("<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Secret</p></body></html>",
                doc => doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("other-owner", "other-user")));

            //control: adding to a plain file still works
            Assert.IsNull(RenderWithPrepended(plain, null), "A plain file can be added to");

            //adding to an encrypted file, without a password
            var ex = RenderWithPrepended(encrypted, null);
            Assert.IsNotNull(ex, "An encrypted file cannot be added to");
            StringAssert.Contains(AllMessages(ex), "is encrypted (password protected)");

            //adding to an encrypted file, with our own password - still not ours, so still an error
            ex = RenderWithPrepended(encrypted, doc => doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("owner-pw", "user-pw"));
            Assert.IsNotNull(ex, "Another encrypted file cannot be added to with a new password");
            StringAssert.Contains(AllMessages(ex), "is encrypted (password protected)");
            Assert.IsFalse(AllMessages(ex).Contains("owner-pw"), "No password in the error");

            //adding a password to an update of a plain file
            ex = RenderWithPrepended(plain, doc => doc.RenderOptions.PasswordProvider = new DocumentPasswordProvider("owner-pw", "user-pw"));
            Assert.IsNotNull(ex, "Encryption cannot be added in an update");
            StringAssert.Contains(AllMessages(ex), "not encrypted");
        }
    }
}
