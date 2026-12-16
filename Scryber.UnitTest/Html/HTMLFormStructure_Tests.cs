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

        [TestCategory(TestCategory)]
        [TestMethod()]
        public void FormStructure_05_FieldsOutsideAFormHaveNoParent()
        {
            var reader = Render("<input type='text' name='loose' value='x' />", "FormStructure_05_NoForm.pdf");

            var widget = GetDictionary(reader, GetFirstPageAnnots(reader).Single());
            Assert.IsFalse(widget.ContainsKey((PDFName)"Parent"), "No form, so no /Parent");
            Assert.AreEqual("loose", FullNameOf(reader, widget));
        }
    }
}
