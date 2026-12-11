using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.Html.Components;

namespace Scryber.Core.UnitTests.Binding
{
    /// <summary>
    /// An attribute, title or meta content that holds more than one {{ }} expression, with or without text between them.
    /// </summary>
    [TestClass]
    public class MultiExpressionAttribute_Tests
    {
        private static readonly object Model = new { first = "Ada", last = "Lovelace", size = 12, colour = "red" };

        private static Document Bind(string head, string body)
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><head>" + head + "</head><body>" + body + "</body></html>";
            var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent);
            doc.Params["model"] = Model;
            doc.InitializeAndLoad(OutputFormat.PDF);
            doc.DataBind(OutputFormat.PDF);
            return doc;
        }

        private static string RenderText(string body)
        {
            var src = "<html xmlns='http://www.w3.org/1999/xhtml'><body>" + body + "</body></html>";
            using (var doc = Document.ParseDocument(new StringReader(src), ParseSourceType.DynamicContent))
            {
                doc.Params["model"] = Model;
                var ms = new MemoryStream();
                doc.SaveAsPDF(ms);
                return Generation.PanelContent_Tests.TextOf(ms.ToArray());
            }
        }

        [TestMethod]
        public void MultiExpr_01_Attribute_TwoExpressions_StartAndEnd()
        {
            using (var doc = Bind("", "<div id='d' title='{{model.first}} {{model.last}}'>x</div>"))
            {
                var div = doc.FindAComponentById("d") as HTMLDiv;
                Assert.AreEqual("Ada Lovelace", div.OutlineTitle);
            }
        }

        [TestMethod]
        public void MultiExpr_02_Attribute_TwoExpressions_Adjacent()
        {
            using (var doc = Bind("", "<div id='d' title='{{model.first}}{{model.last}}'>x</div>"))
            {
                var div = doc.FindAComponentById("d") as HTMLDiv;
                Assert.AreEqual("AdaLovelace", div.OutlineTitle);
            }
        }

        [TestMethod]
        public void MultiExpr_03_Attribute_TextAroundExpressions()
        {
            using (var doc = Bind("", "<div id='d' title='By {{model.first}} {{model.last}}.'>x</div>"))
            {
                var div = doc.FindAComponentById("d") as HTMLDiv;
                Assert.AreEqual("By Ada Lovelace.", div.OutlineTitle);
            }
        }

        [TestMethod]
        public void MultiExpr_04_Attribute_SingleExpression_Unchanged()
        {
            using (var doc = Bind("", "<div id='d' title='{{model.first}}'>x</div>"))
            {
                var div = doc.FindAComponentById("d") as HTMLDiv;
                Assert.AreEqual("Ada", div.OutlineTitle);
            }
        }

        [TestMethod]
        public void MultiExpr_05_Class_TwoExpressions()
        {
            using (var doc = Bind("", "<div id='d' class='{{model.colour}} {{model.first}}'>x</div>"))
            {
                var div = doc.FindAComponentById("d") as HTMLDiv;
                Assert.AreEqual("red Ada", div.StyleClass);
            }
        }

        [TestMethod]
        public void MultiExpr_06_Title_TwoExpressions()
        {
            using (var doc = Bind("<title>{{model.first}} {{model.last}}</title>", "<p>x</p>"))
            {
                Assert.AreEqual("Ada Lovelace", doc.Info.Title);
            }
        }

        [TestMethod]
        public void MultiExpr_07_Meta_TwoExpressions()
        {
            using (var doc = Bind("<meta name='author' content='{{model.first}} {{model.last}}' />", "<p>x</p>"))
            {
                Assert.AreEqual("Ada Lovelace", doc.Info.Author);
            }
        }

        [TestMethod]
        public void MultiExpr_08_Text_TwoExpressions_StillWorks()
        {
            Assert.AreEqual("Ada Lovelace ", RenderText("<p>{{model.first}} {{model.last}}</p>"));
        }

        [TestMethod]
        public void MultiExpr_09_SvgAttribute_TwoExpressions()
        {
            var src = "<svg xmlns='http://www.w3.org/2000/svg' width='100' height='40'>"
                      + "<text id='t' x='0' y='20' font-family='{{model.first}}{{model.last}}'>{{model.first}} {{model.last}}</text></svg>";
            Assert.AreEqual("Ada Lovelace", RenderText(src).Trim());
        }
    }
}
