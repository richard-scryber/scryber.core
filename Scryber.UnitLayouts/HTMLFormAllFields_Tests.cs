using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF;
using Scryber.PDF.Native;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// A single, comprehensive layout test covering every AcroForm field type built across
    /// Phases 0-5 (text, password, textarea, select/option, checkbox, radio group, submit
    /// button, reset button) all within one &lt;form&gt;, verifying the real generated PDF
    /// structure - grouping under one /Kids array, per-field /FT and /Ff, the select's /Opt,
    /// the checkbox/radio nested /AP, and the submit/reset /A actions.
    /// </summary>
    [TestClass()]
    public class HTMLFormAllFields_Tests
    {
        private const string TestCategory = "Html-Forms";

        private const string FormTemplatePath = "Content/HTML/Forms/AllFieldTypes.html";

        private static PDFDictionary GetDictionary(PDFReader reader, PDFObjectRef oref)
        {
            Assert.IsNotNull(oref);
            var obj = reader.GetObject(oref);
            Assert.IsNotNull(obj, "Could not resolve object " + oref);
            return obj.GetContents() as PDFDictionary;
        }

        private static string NameOf(PDFDictionary dict)
        {
            dict.TryGetValue("T", out var t);
            return (t as PDFString)?.Value;
        }

        private const string FourFormsTemplatePath = "Content/HTML/Forms/AllFieldTypes_FourForms.html";

        private static long Flags(PDFDictionary dict)
        {
            return dict.TryGetValue("Ff", out var ff) ? ((PDFNumber)ff).Value : 0;
        }

        private static string NameValue(PDFDictionary dict, string key)
        {
            return dict.TryGetValue(key, out var value) ? (value as PDFName)?.Value : null;
        }

        private static string StringValue(PDFDictionary dict, string key)
        {
            return dict.TryGetValue(key, out var value) ? (value as PDFString)?.Value : null;
        }

        /// <summary>
        /// A fixed copy of the all-field-types page (AllFieldTypes.html is the one that keeps changing while forms
        /// are worked on): four forms - a named one, two without a name, and one with a signature - with every field
        /// type, flex layouts and an absolutely positioned field. Checks the whole /AcroForm tree it generates.
        /// </summary>
        [TestCategory(TestCategory)]
        [TestMethod()]
        public void AllFieldTypes_FourForms_GenerateCorrectStructure()
        {
            var template = DocStreams.AssertGetTemplatePath(FourFormsTemplatePath);
            var doc = Document.ParseHtmlDocument(template);

            using var stream = DocStreams.GetOutputStream("HTMLFormAllFields_FourForms.pdf");
            doc.SaveAsPDF(stream);
            stream.Flush();

            var reader = PDFReader.Create(stream, new Scryber.Logging.DoNothingTraceLog(TraceRecordLevel.Diagnostic));

            var catalog = GetDictionary(reader, reader.DocumentCatalogRef.Reference);
            Assert.IsTrue(catalog.TryGetValue("AcroForm", out var acroFormEntry));
            var acroForm = GetDictionary(reader, acroFormEntry as PDFObjectRef);

            // ---- the four forms: the named one keeps its name, the others are form1, form2, form3 ----
            Assert.IsTrue(acroForm.TryGetValue("Fields", out var fieldsEntry));
            var rootFields = (PDFArray)fieldsEntry;
            Assert.AreEqual(4, rootFields.Count, "One node for each <form>");

            var forms = new Dictionary<string, List<PDFDictionary>>();
            foreach (PDFObjectRef formRef in rootFields)
            {
                var form = GetDictionary(reader, formRef);
                Assert.IsFalse(form.ContainsKey((PDFName)"Parent"), "A form is at the top of the tree");
                Assert.IsTrue(form.TryGetValue("Kids", out var kidsEntry), "The form " + NameOf(form) + " has /Kids");

                var kids = new List<PDFDictionary>();
                foreach (PDFObjectRef kidRef in (PDFArray)kidsEntry)
                {
                    var kid = GetDictionary(reader, kidRef);
                    Assert.IsTrue(kid.TryGetValue("Parent", out var parent), NameOf(kid) + " names its form as /Parent");
                    Assert.AreEqual(formRef.Number, ((PDFObjectRef)parent).Number, NameOf(kid) + " has the form that lists it as /Parent");
                    kids.Add(kid);
                }
                forms.Add(NameOf(form), kids);
            }
            CollectionAssert.AreEqual(new[] { "registration", "form1", "form2", "form3" }, forms.Keys.ToArray());

            // ---- registration: text, password, textarea, select ----
            var registration = forms["registration"];
            CollectionAssert.AreEqual(new[] { "fullname", "pwd", "notes", "country" }, registration.Select(NameOf).ToArray());

            var fullname = registration[0];
            Assert.AreEqual("Tx", NameValue(fullname, "FT"));
            Assert.AreEqual("Jane Doe", StringValue(fullname, "V"));

            var pwd = registration[1];
            Assert.AreEqual("Tx", NameValue(pwd, "FT"));
            Assert.AreEqual(8192L, Flags(pwd), "Password flag");

            var notes = registration[2];
            Assert.AreEqual("Tx", NameValue(notes, "FT"));
            Assert.AreEqual(4096L, Flags(notes), "MultiLine flag");
            //as in a browser, the text is kept as written - the source indentation included
            Assert.AreEqual("        Some notes\n    That should\n    Appear on new lines\n    ", StringValue(notes, "V"));

            var country = registration[3];
            Assert.AreEqual("Ch", NameValue(country, "FT"));
            Assert.AreEqual(131072L | 2L, Flags(country), "Combo, and Required");
            Assert.AreEqual("UK", StringValue(country, "V"));
            Assert.IsTrue(country.TryGetValue("Opt", out var optEntry));
            Assert.AreEqual(3, ((PDFArray)optEntry).Count);

            // ---- form1: two text fields (one required), a submit and a reset button ----
            var form1 = forms["form1"];
            Assert.AreEqual(4, form1.Count);
            Assert.AreEqual(2L, Flags(form1.Single(f => NameOf(f) == "fullname_other")), "Required");
            Assert.AreEqual("Jane Doe", StringValue(form1.Single(f => NameOf(f) == "fullname"), "V"), "The same field name as in registration, a different field");

            var submit = form1.Single(f => f.TryGetValue("MK", out var mk) && StringValue((PDFDictionary)mk, "CA") == "Submit Form");
            Assert.AreEqual("Btn", NameValue(submit, "FT"));
            Assert.AreEqual(65536L, Flags(submit), "Pushbutton flag");
            Assert.IsTrue(submit.TryGetValue("A", out var submitAction));
            Assert.AreEqual("SubmitForm", NameValue((PDFDictionary)submitAction, "S"));
            ((PDFDictionary)submitAction).TryGetValue("F", out var fileSpec);
            Assert.AreEqual("http://localhost:8080/submit#FDF", StringValue((PDFDictionary)fileSpec, "F"));

            var reset = form1.Single(f => f.TryGetValue("MK", out var mk) && StringValue((PDFDictionary)mk, "CA") == "Reset Form");
            Assert.IsTrue(reset.TryGetValue("A", out var resetAction));
            Assert.AreEqual("ResetForm", NameValue((PDFDictionary)resetAction, "S"));

            // ---- form2: flex column, an absolutely positioned field, a radio group, checkboxes, submit ----
            var form2 = forms["form2"];
            Assert.AreEqual(6, form2.Count, "firstname, lastname, the pronoun radio group, two checkboxes, submit");

            var lastname = form2.Single(f => NameOf(f) == "lastname");
            Assert.IsTrue(lastname.TryGetValue("MaxLen", out var maxLen));
            Assert.AreEqual(5L, ((PDFNumber)maxLen).Value);

            var pronoun = form2.Single(f => NameOf(f) == "pronoun");
            Assert.AreEqual("Btn", NameValue(pronoun, "FT"));
            Assert.AreEqual(32768L, Flags(pronoun), "Radio flag, on the group");
            Assert.AreEqual("Mr", NameValue(pronoun, "V"), "The group's value is the checked radio");
            Assert.IsTrue(pronoun.TryGetValue("Kids", out var radioKids));
            var radioStates = new List<string>();
            foreach (PDFObjectRef radioRef in (PDFArray)radioKids)
            {
                var radio = GetDictionary(reader, radioRef);
                Assert.IsFalse(radio.ContainsKey((PDFName)"T"), "A radio is named by its group");
                radioStates.Add(NameValue(radio, "AS"));
            }
            CollectionAssert.AreEquivalent(new[] { "Mr", "Off" }, radioStates);

            var nuts = form2.Single(f => NameOf(f) == "allergy-nuts");
            Assert.AreEqual("Nuts", NameValue(nuts, "AS"), "Checked");
            var gluten = form2.Single(f => NameOf(f) == "allergy-gluten");
            Assert.AreEqual("Off", NameValue(gluten, "AS"), "Not checked");

            // ---- form3: an unsigned signature field ----
            var signature = forms["form3"].Single();
            Assert.AreEqual("signature", NameOf(signature));
            Assert.AreEqual("Sig", NameValue(signature, "FT"));
            Assert.IsTrue(acroForm.TryGetValue("SigFlags", out var sigFlags), "A signature field sets /SigFlags");
            Assert.AreEqual(1L, ((PDFNumber)sigFlags).Value);

            // ---- every field has its own appearance, which readers use ----
            acroForm.TryGetValue("NeedAppearances", out var need);
            Assert.IsFalse(((PDFBoolean)need).Value);
        }

        private const string CheckBoxTemplatePath = "Content/HTML/Forms/CheckboxAlignmentTypes.html";

        /// <summary>
        /// Tests the vertical alignment of the checkboxes (and radios) with various line sizes.
        /// </summary>
        [TestCategory(TestCategory)]
        [TestMethod]
        public void CheckBox_VerticalAlignment_Test()
        {
            var template = DocStreams.AssertGetTemplatePath(CheckBoxTemplatePath);
            var doc = Document.ParseHtmlDocument(template);

            using var stream = DocStreams.GetOutputStream("HTMLForm_CheckboxAlignmentTypes.pdf");
            //doc.RenderOptions.Compression = OutputCompressionType.None;
            doc.SaveAsPDF(stream);
            stream.Flush();
        }
    }
}
