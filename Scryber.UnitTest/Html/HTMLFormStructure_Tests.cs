using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF;
using Scryber.PDF.Native;

namespace Scryber.Core.UnitTests.Html
{
    /// <summary>
    /// The AcroForm field tree a reader builds field names from. Each field (and radio group) inside a &lt;form&gt;
    /// must name the form node as its /Parent - readers build a field's full name by walking /Parent up, so without
    /// it two forms with a field of the same name are one field. Each widget is on its page's /Annots once, and an
    /// empty field is still in the document.
    /// </summary>
    [TestClass()]
    public class HTMLFormStructure_Tests
    {
        private const string TestCategory = "Html-Forms";

        private static PDFReader Render(string bodyHtml, string fileName)
        {
            var src = "<html><body>" + bodyHtml + "</body></html>";
            var doc = Document.ParseHtmlDocument(new StringReader(src));

            var stream = DocStreams.GetOutputStream(fileName);
            doc.SaveAsPDF(stream);
            stream.Flush();

            return PDFReader.Create(stream, new Scryber.Logging.DoNothingTraceLog(TraceRecordLevel.Diagnostic));
        }

        private static IPDFFileObject Resolve(PDFReader reader, IPDFFileObject value)
        {
            if (value is PDFObjectRef oref)
                return reader.GetObject(oref).GetContents();
            return value;
        }

        private static PDFDictionary GetDictionary(PDFReader reader, IPDFFileObject value)
        {
            var dict = Resolve(reader, value) as PDFDictionary;
            Assert.IsNotNull(dict, "Expected a dictionary for " + value);
            return dict;
        }

        private static string NameOf(PDFDictionary dict)
        {
            return dict.TryGetValue("T", out var t) ? (t as PDFString)?.Value : null;
        }

        /// <summary>
        /// The fully qualified field name a reader builds - each /T from the field up through its /Parent chain.
        /// </summary>
        private static string FullNameOf(PDFReader reader, PDFDictionary field)
        {
            var parts = new List<string>();
            var current = field;
            int depth = 0;
            while (null != current && depth++ < 10)
            {
                var name = NameOf(current);
                if (!string.IsNullOrEmpty(name))
                    parts.Insert(0, name);

                current = current.TryGetValue("Parent", out var parent) ? GetDictionary(reader, parent) : null;
            }
            return string.Join(".", parts);
        }

        private static PDFDictionary GetAcroForm(PDFReader reader)
        {
            var catalog = GetDictionary(reader, reader.DocumentCatalogRef.Reference);
            Assert.IsTrue(catalog.TryGetValue("AcroForm", out var acroForm), "The catalog has an /AcroForm");
            return GetDictionary(reader, acroForm);
        }

        private static List<PDFObjectRef> GetFirstPageAnnots(PDFReader reader)
        {
            var catalog = GetDictionary(reader, reader.DocumentCatalogRef.Reference);
            catalog.TryGetValue("Pages", out var pagesRef);
            var pages = GetDictionary(reader, pagesRef);
            pages.TryGetValue("Kids", out var kids);
            var page = GetDictionary(reader, ((PDFArray)Resolve(reader, kids))[0]);
            Assert.IsTrue(page.TryGetValue("Annots", out var annots), "The page has /Annots");
            return ((PDFArray)Resolve(reader, annots)).Cast<PDFObjectRef>().ToList();
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_01_EachWidgetIsOnThePageOnce()
        {
            var reader = Render("<form name='f'>" +
                                "<input type='text' name='t1' value='Jane' />" +
                                "<textarea name='ta' rows='2' cols='10'>Notes</textarea>" +
                                "<select name='s1'><option value='a'>Apple</option><option value='b' selected='selected'>Banana</option></select>" +
                                "<input type='checkbox' name='c1' value='yes' />" +
                                "<input type='submit' value='Send' />" +
                                "</form>", "FormStructure_01_Annots.pdf");

            var annots = GetFirstPageAnnots(reader);
            var numbers = annots.Select(a => a.Number).ToList();

            Assert.AreEqual(5, numbers.Count, "One widget for each of the five fields");
            Assert.AreEqual(numbers.Count, numbers.Distinct().Count(), "No widget is listed twice: " + string.Join(", ", numbers));
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_02_TwoFormsWithTheSameFieldNamesAreSeparateFields()
        {
            var reader = Render("<form name='billing'><input type='text' name='name' value='Jane' /></form>" +
                                "<form name='shipping'><input type='text' name='name' value='Joe' /></form>",
                                "FormStructure_02_TwoForms.pdf");

            var acroForm = GetAcroForm(reader);
            acroForm.TryGetValue("Fields", out var fieldsEntry);
            var forms = ((PDFArray)Resolve(reader, fieldsEntry)).ToList();
            Assert.AreEqual(2, forms.Count, "One node for each form");

            var names = new Dictionary<string, string>();
            foreach (var formRef in forms)
            {
                var form = GetDictionary(reader, formRef);
                Assert.IsTrue(form.TryGetValue("Kids", out var kidsEntry), "The form " + NameOf(form) + " has /Kids");

                foreach (var kidRef in (PDFArray)Resolve(reader, kidsEntry))
                {
                    var kid = GetDictionary(reader, kidRef);
                    Assert.IsTrue(kid.TryGetValue("Parent", out var parent), "The field " + NameOf(kid) + " names its form as /Parent");
                    Assert.AreEqual(((PDFObjectRef)formRef).Number, ((PDFObjectRef)parent).Number, "The /Parent is the form that lists it in /Kids");

                    kid.TryGetValue("V", out var value);
                    names[FullNameOf(reader, kid)] = (value as PDFString)?.Value;
                }
            }

            //a reader builds the names from the page's widgets, walking /Parent up
            var fromPage = GetFirstPageAnnots(reader).Select(a => FullNameOf(reader, GetDictionary(reader, a))).ToList();

            CollectionAssert.AreEquivalent(new[] { "billing.name", "shipping.name" }, names.Keys.ToArray());
            CollectionAssert.AreEquivalent(new[] { "billing.name", "shipping.name" }, fromPage);
            Assert.AreEqual("Jane", names["billing.name"]);
            Assert.AreEqual("Joe", names["shipping.name"]);
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_03_RadioGroupsInTwoFormsAreSeparateGroups()
        {
            var reader = Render("<form name='billing'>" +
                                "<input type='radio' name='pay' value='card' checked='checked' /><input type='radio' name='pay' value='cash' /></form>" +
                                "<form name='shipping'>" +
                                "<input type='radio' name='pay' value='card' /><input type='radio' name='pay' value='cash' checked='checked' /></form>",
                                "FormStructure_03_RadioGroups.pdf");

            var groups = new Dictionary<string, string>();
            foreach (var annot in GetFirstPageAnnots(reader))
            {
                var widget = GetDictionary(reader, annot);
                Assert.IsTrue(widget.TryGetValue("Parent", out var groupRef), "A radio names its group as /Parent");

                var group = GetDictionary(reader, groupRef);
                Assert.IsTrue(group.TryGetValue("Parent", out _), "The radio group names its form as /Parent");

                group.TryGetValue("V", out var selected);
                groups[FullNameOf(reader, widget)] = (selected as PDFName)?.Value;
            }

            CollectionAssert.AreEquivalent(new[] { "billing.pay", "shipping.pay" }, groups.Keys.ToArray());
            Assert.AreEqual("card", groups["billing.pay"]);
            Assert.AreEqual("cash", groups["shipping.pay"]);
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_04_EmptyTextFieldIsInTheDocument()
        {
            var reader = Render("<form name='f'><input type='text' name='blank' /><input type='text' name='filled' value='x' /></form>",
                                "FormStructure_04_EmptyField.pdf");

            var widgets = GetFirstPageAnnots(reader).Select(a => GetDictionary(reader, a)).ToList();
            var blank = widgets.SingleOrDefault(w => NameOf(w) == "blank");

            Assert.IsNotNull(blank, "The empty field has a widget");
            Assert.IsFalse(blank.ContainsKey((PDFName)"V"), "It has no value");
            Assert.IsTrue(blank.TryGetValue("AP", out var ap), "It has an appearance");
            Assert.IsTrue(((PDFDictionary)Resolve(reader, ap)).ContainsKey((PDFName)"N"), "It has a normal appearance");
            Assert.AreEqual("f.blank", FullNameOf(reader, blank));
        }

        private static List<string> FieldNames(PDFReader reader)
        {
            return GetFirstPageAnnots(reader).Select(a => FullNameOf(reader, GetDictionary(reader, a))).ToList();
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_06_UnnamedFormsHaveStableNames()
        {
            //without a name or id, a form is form1, form2... - not its generated id, whose stem changes every time
            var html = "<form><input type='text' name='name' value='a' /></form>" +
                       "<form><input type='text' name='name' value='b' /></form>";

            var first = FieldNames(Render(html, "FormStructure_06_Unnamed_A.pdf"));
            var second = FieldNames(Render(html, "FormStructure_06_Unnamed_B.pdf"));

            CollectionAssert.AreEqual(new[] { "form1.name", "form2.name" }, first);
            CollectionAssert.AreEqual(first, second, "The same names each time the document is generated");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_07_FormNameThenIdThenGenerated()
        {
            var reader = Render("<form id='byId' name='byName'><input type='text' name='a' value='1' /></form>" +
                                "<form id='onlyId'><input type='text' name='b' value='2' /></form>" +
                                "<form><input type='text' name='c' value='3' /></form>",
                                "FormStructure_07_Names.pdf");

            CollectionAssert.AreEqual(new[] { "byName.a", "onlyId.b", "form1.c" }, FieldNames(reader));
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_08_TwoFormsWithTheSameNameIsAnError()
        {
            var html = "<html><body><form name='same'><input type='text' name='a' value='1' /></form>" +
                       "<form name='same'><input type='text' name='a' value='2' /></form></body></html>";

            //strict - the document fails, with an error that says what to do
            var strict = Document.ParseHtmlDocument(new StringReader(html));
            strict.ConformanceMode = ParserConformanceMode.Strict;
            Exception error = null;
            try
            {
                using (var ms = new MemoryStream())
                    strict.SaveAsPDF(ms);
            }
            catch (Exception ex)
            {
                error = ex;
            }

            Assert.IsNotNull(error, "Two forms with the same name fail in strict mode");
            var messages = new List<string>();
            for (var ex = error; null != ex; ex = ex.InnerException)
                messages.Add(ex.Message);
            Assert.IsTrue(messages.Any(m => m.Contains("same PDF field name 'same'") && m.Contains("Give each form its own name or id")),
                "The error names the clash and the fix: " + string.Join(" | ", messages));

            //lax - the document is still generated, and the error is in the log
            var lax = Document.ParseHtmlDocument(new StringReader(html));
            lax.ConformanceMode = ParserConformanceMode.Lax;
            var log = new Scryber.Logging.CollectorTraceLog(TraceRecordLevel.Errors, "Test", true);
            ((Scryber.IParsedDocument)lax).SetTraceLog(log);
            using (var ms = new MemoryStream())
                lax.SaveAsPDF(ms);

            Assert.IsTrue(log.Any(e => e.Message.Contains("same PDF field name 'same'")), "The clash is logged as an error");
        }

        [TestCategory(TestCategory)]
        [Ignore("Form fields inside a frame are not written to the PDF yet - the field is laid out but has no widget. When they are, this checks a frame form and a page form do not clash.")]
        [TestMethod()]
        public void FormStructure_09_UnnamedFormsInAFrameAndThePage()
        {
            //the frame's content is a document of its own - its unnamed form must not clash with the page's
            var html = "<html xmlns='http://www.w3.org/1999/xhtml'><body>" +
                       "<form><input type='text' name='name' value='outer' /></form>" +
                       "<iframe data-content='{{inner}}' allow='inner-forms any'></iframe>" +
                       "</body></html>";
            var inner = "<html xmlns='http://www.w3.org/1999/xhtml'><body><form><input type='text' name='name' value='inner' /></form></body></html>";

            var doc = Document.ParseDocument(new StringReader(html), ParseSourceType.DynamicContent);
            doc.Params["inner"] = inner;
            var log = new Scryber.Logging.CollectorTraceLog(TraceRecordLevel.Errors, "Test", true);
            ((Scryber.IParsedDocument)doc).SetTraceLog(log);

            var stream = DocStreams.GetOutputStream("FormStructure_09_Frame.pdf");
            doc.SaveAsPDF(stream);
            stream.Flush();
            var reader = PDFReader.Create(stream, new Scryber.Logging.DoNothingTraceLog(TraceRecordLevel.Diagnostic));

            var names = FieldNames(reader);
            Assert.AreEqual(2, names.Count, "Both fields are in the document: " + string.Join(", ", names));
            Assert.AreEqual(2, names.Distinct().Count(), "The two fields have different full names: " + string.Join(", ", names));
            Assert.IsFalse(log.Any(e => e.Message.Contains("same PDF field name")), "No clash is reported");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_10_UnnamedFieldsHaveStableNames()
        {
            //no name: an id from the template, or a generated name without the document stem
            var html = "<form name='f'><input type='text' id='byId' value='a' /><input type='text' value='b' /><input type='submit' value='Go' /></form>";

            var first = FieldNames(Render(html, "FormStructure_10_Unnamed_A.pdf"));
            var second = FieldNames(Render(html, "FormStructure_10_Unnamed_B.pdf"));

            Assert.AreEqual(3, first.Count);
            Assert.AreEqual("f.byId", first[0], "The id from the template");
            CollectionAssert.AreEqual(first, second, "The same names each time the document is generated: " + string.Join(", ", first));
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_11_CheckboxValueWithSpacesAndDelimiters()
        {
            //the on state is a PDF name - the value is written with #xx escapes, and must read back the same
            var value = "Nuts & seeds (50%) / #1";
            var reader = Render("<form name='f'><input type='checkbox' name='c' value='" + value.Replace("&", "&amp;") + "' checked='checked' /></form>",
                                "FormStructure_11_CheckboxValue.pdf");

            var widget = GetDictionary(reader, GetFirstPageAnnots(reader).Single());
            widget.TryGetValue("AS", out var state);
            Assert.AreEqual(value, (state as PDFName)?.Value, "The current state is the value");

            widget.TryGetValue("AP", out var ap);
            GetDictionary(reader, ap).TryGetValue("N", out var normal);
            var states = GetDictionary(reader, normal).Keys.Select(k => k.Value).ToList();
            CollectionAssert.Contains(states, value, "There is an appearance for the value: " + string.Join(" | ", states));
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_05_FieldsOutsideAFormHaveNoParent()
        {
            var reader = Render("<input type='text' name='loose' value='x' />", "FormStructure_05_NoForm.pdf");

            var widget = GetDictionary(reader, GetFirstPageAnnots(reader).Single());
            Assert.IsFalse(widget.ContainsKey((PDFName)"Parent"), "No form, so no /Parent");
            Assert.AreEqual("loose", FullNameOf(reader, widget));
        }

        private static List<PDFDictionary> AllWidgets(PDFReader reader)
        {
            var catalog = GetDictionary(reader, reader.DocumentCatalogRef.Reference);
            catalog.TryGetValue("Pages", out var pagesRef);
            GetDictionary(reader, pagesRef).TryGetValue("Kids", out var kids);

            var widgets = new List<PDFDictionary>();
            foreach (var pageRef in (PDFArray)Resolve(reader, kids))
            {
                var page = GetDictionary(reader, pageRef);
                if (page.TryGetValue("Annots", out var annots))
                    widgets.AddRange(((PDFArray)Resolve(reader, annots)).Select(a => GetDictionary(reader, a)));
            }
            return widgets;
        }

        /// <summary>
        /// The action of the widget with the full name, and the full names of the fields its /Fields lists (null if it has none).
        /// </summary>
        private static (PDFDictionary action, List<string> fields) ActionOf(PDFReader reader, string fullName)
        {
            var widget = AllWidgets(reader).Single(w => FullNameOf(reader, w) == fullName);
            if (!widget.TryGetValue("A", out var actionEntry))
                return (null, null);

            var action = GetDictionary(reader, actionEntry);
            if (!action.TryGetValue("Fields", out var fieldsEntry))
                return (action, null);

            var names = ((PDFArray)Resolve(reader, fieldsEntry)).Select(f => FullNameOf(reader, GetDictionary(reader, f))).ToList();
            names.Sort(StringComparer.Ordinal);
            return (action, names);
        }

        private const string TwoFormsWithButtons =
            "<form name='news' action='https://example.com/news'>" +
            "<input type='text' name='email' value='a@b.c' /><input type='submit' name='join' value='Join' /><input type='reset' name='clear' value='Clear' />" +
            "</form>" +
            "<form name='pay' action='https://example.com/pay'>" +
            "<input type='text' name='card' value='4111' />" +
            "<input type='radio' name='method' value='visa' checked='checked' /><input type='radio' name='method' value='amex' />" +
            "<input type='submit' name='send' value='Pay' /><input type='reset' name='clear' value='Clear' />" +
            "</form>";

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_12_SubmitSendsItsOwnFormOnly()
        {
            var reader = Render(TwoFormsWithButtons, "FormStructure_12_SubmitOwnForm.pdf");

            var (newsAction, news) = ActionOf(reader, "news.join");
            Assert.AreEqual("SubmitForm", ((PDFName)newsAction["S"]).Value);
            Assert.IsNotNull(news, "The submit lists its fields - without /Fields a reader sends every form");
            CollectionAssert.AreEqual(new[] { "news.clear", "news.email", "news.join" }, news, string.Join(", ", news));

            var (_, pay) = ActionOf(reader, "pay.send");
            Assert.IsNotNull(pay);
            CollectionAssert.AreEqual(new[] { "pay.card", "pay.clear", "pay.method", "pay.send" }, pay, string.Join(", ", pay));
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_13_ResetClearsItsOwnFormOnly()
        {
            var reader = Render(TwoFormsWithButtons, "FormStructure_13_ResetOwnForm.pdf");

            var (action, news) = ActionOf(reader, "news.clear");
            Assert.AreEqual("ResetForm", ((PDFName)action["S"]).Value);
            Assert.IsNotNull(news, "The reset lists its fields - without /Fields a reader clears every form");
            CollectionAssert.AreEqual(new[] { "news.clear", "news.email", "news.join" }, news);

            var (_, pay) = ActionOf(reader, "pay.clear");
            CollectionAssert.AreEqual(new[] { "pay.card", "pay.clear", "pay.method", "pay.send" }, pay);
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_14_ResetOutsideAFormDoesNothing()
        {
            var reader = Render("<form name='f'><input type='text' name='kept' value='x' /></form>" +
                                "<input type='reset' name='loose' value='Clear' />",
                                "FormStructure_14_LooseReset.pdf");

            var (action, _) = ActionOf(reader, "loose");
            Assert.IsNull(action, "A reset outside a form has nothing to reset, as in HTML");
        }

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_15_SubmitListsFieldsOnLaterPages()
        {
            //the button is written with page one, before the field on page two
            var reader = Render("<form name='long' action='https://example.com/long'>" +
                                "<input type='submit' name='send' value='Send' />" +
                                "<div style='page-break-before: always'><input type='text' name='later' value='x' /></div>" +
                                "</form>",
                                "FormStructure_15_LaterPages.pdf");

            var (_, fields) = ActionOf(reader, "long.send");
            CollectionAssert.AreEqual(new[] { "long.later", "long.send" }, fields);
        }
    }
}
