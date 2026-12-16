using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;

namespace Scryber.Core.UnitTests.Binding
{
    /// <summary>
    /// var data-value only takes a binding expression - a literal value should fail with a message that says so.
    /// </summary>
    [TestClass]
    public class VarLiteralValue_Tests
    {
        private static Exception ParseError(string body)
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><body>" + body + "</body></html>";
            try
            {
                using (var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent))
                {
                    var ms = new MemoryStream();
                    doc.SaveAsPDF(ms);
                }
                return null;
            }
            catch (Exception ex)
            {
                return ex;
            }
        }

        private static string AllMessages(Exception ex)
        {
            var all = "";
            while (null != ex) { all += ex.Message + " | "; ex = ex.InnerException; }
            return all;
        }

        [TestMethod]
        public void VarLiteral_01_LiteralNumber_ClearMessage()
        {
            var ex = ParseError("<var data-id='total' data-value='12' /><p>{{total}}</p>");
            Assert.IsNotNull(ex, "A literal data-value should fail");
            var msg = AllMessages(ex);
            Assert.IsFalse(msg.Contains("Object reference not set"), msg);
            StringAssert.Contains(msg, "'data-value' attribute only accepts a binding expression");
            StringAssert.Contains(msg, "data-value=\"{{12}}\"");
        }

        [TestMethod]
        public void VarLiteral_02_BoundValue_StillWorks()
        {
            Assert.IsNull(ParseError("<var data-id='total' data-value='{{12}}' /><p>{{total}}</p>"));
        }
    }
}
