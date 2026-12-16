using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.PDF;
using Scryber.PDF.Native;

namespace Scryber.Core.UnitTests.Html
{
    /// <summary>
    /// Every field and button renders its own appearance stream (/AP), laid out by the engine, and the /AcroForm
    /// sets /NeedAppearances false so readers use them rather than regenerate their own. Text fields, text areas
    /// and selects have a normal (/N) appearance showing their value; checkboxes and radios have an /N appearance
    /// for each state (Off and their own on value); buttons lay out separate normal, rollover (/R) and down (/D)
    /// appearances, from their :hover and :active styles.
    /// </summary>
    [TestClass()]
    public class HTMLFormFieldStates_Tests
    {
        private const string TestCategory = "Html-Forms";

        private class Rendered
        {
            public PDFReader Reader;
            public PDFDictionary AcroForm;
            public List<PDFDictionary> Widgets;
            public byte[] FileData;
        }

        private static Rendered Render(string css, string bodyHtml, string fileName)
        {
            var src = "<html><head><style>" + css + "</style></head><body>" + bodyHtml + "</body></html>";
            var doc = Document.ParseHtmlDocument(new StringReader(src));
            doc.RenderOptions.Compression = OutputCompressionType.None; //so the appearance content can be read

            var stream = DocStreams.GetOutputStream(fileName);
            doc.SaveAsPDF(stream);
            stream.Flush();

            var data = new MemoryStream();
            stream.Position = 0;
            stream.CopyTo(data);

            var reader = PDFReader.Create(stream, new Scryber.Logging.DoNothingTraceLog(TraceRecordLevel.Diagnostic));
            var result = new Rendered() { Reader = reader, FileData = data.ToArray() };

            var catalog = GetDictionary(reader, reader.DocumentCatalogRef.Reference);
            Assert.IsTrue(catalog.TryGetValue("AcroForm", out var acroForm), "The catalog has an /AcroForm");
            result.AcroForm = GetDictionary(reader, acroForm);

            catalog.TryGetValue("Pages", out var pagesRef);
            var pages = GetDictionary(reader, pagesRef);
            pages.TryGetValue("Kids", out var kids);
            var page = GetDictionary(reader, ((PDFArray)Resolve(reader, kids))[0]);
            Assert.IsTrue(page.TryGetValue("Annots", out var annots), "The page has /Annots");
            result.Widgets = ((PDFArray)Resolve(reader, annots)).Select(a => GetDictionary(reader, a)).ToList();

            return result;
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

        private static PDFDictionary GetWidget(Rendered rendered, string name)
        {
            var widget = rendered.Widgets.SingleOrDefault(w => NameOf(w) == name);
            Assert.IsNotNull(widget, "There is a widget for the field '" + name + "'");
            return widget;
        }

        private static PDFDictionary GetAppearances(Rendered rendered, PDFDictionary widget)
        {
            Assert.IsTrue(widget.TryGetValue("AP", out var ap), "The field " + NameOf(widget) + " has its own appearance (/AP)");
            return GetDictionary(rendered.Reader, ap);
        }

        /// <summary>
        /// Asserts the entry is a reference to a form XObject stream, and returns the stream's content as text.
        /// </summary>
        private static string AssertAppearanceStream(Rendered rendered, IPDFFileObject entry, string description)
        {
            Assert.IsInstanceOfType(entry, typeof(PDFObjectRef), description + " is a reference to a stream");
            var obj = rendered.Reader.GetObject((PDFObjectRef)entry);
            Assert.IsTrue(obj.HasStream, description + " has stream content");

            var dict = obj.GetContents() as PDFDictionary;
            Assert.IsNotNull(dict, description + " has a dictionary");
            dict.TryGetValue("Subtype", out var subtype);
            Assert.AreEqual("Form", (subtype as PDFName)?.Value, description + " is a form XObject");
            Assert.IsTrue(dict.ContainsKey((PDFName)"BBox"), description + " has a /BBox");

            return Encoding.Latin1.GetString(obj.GetStreamData());
        }

        private static long RefNumber(IPDFFileObject entry)
        {
            return ((PDFObjectRef)entry).Number;
        }

        /// <summary>
        /// True if the content draws the text, as a literal (text) string or a hex &lt;...&gt; string.
        /// </summary>
        private static bool DrawsText(string content, string text)
        {
            return content.Contains("(" + text) || content.Contains("<" + Convert.ToHexString(Encoding.ASCII.GetBytes(text)));
        }

        private static void AssertNeedAppearancesFalse(Rendered rendered)
        {
            Assert.IsTrue(rendered.AcroForm.TryGetValue("NeedAppearances", out var need), "/AcroForm declares /NeedAppearances");
            Assert.IsInstanceOfType(need, typeof(PDFBoolean));
            Assert.IsFalse(((PDFBoolean)need).Value, "Readers use our own appearances, rather than regenerate them");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_01_TextInputHasItsOwnAppearance()
        {
            var rendered = Render("", "<input type='text' name='name' value='Jane' />", "FieldStates_01_Text.pdf");

            var ap = GetAppearances(rendered, GetWidget(rendered, "name"));
            Assert.IsTrue(ap.TryGetValue("N", out var normal), "A normal appearance");
            var content = AssertAppearanceStream(rendered, normal, "The normal appearance");
            Assert.IsTrue(DrawsText(content, "Jane"), "It draws the value: " + content);

            AssertNeedAppearancesFalse(rendered);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_10_TextFieldsHaveANormalAppearanceOnly()
        {
            //readers other than Acrobat never show a text field's /R or /D - so, for now, :hover and :active are not
            //drawn for text fields, even when a rule matches
            var rendered = Render("input:hover, textarea:hover { border-color: red; } input:active, textarea:active { border-color: blue; }",
                "<input type='text' name='name' value='Jane' /><input type='password' name='pwd' value='x' />" +
                "<textarea name='notes'>Notes</textarea>",
                "FieldStates_10_TextNormalOnly.pdf");

            foreach (var name in new[] { "name", "pwd", "notes" })
            {
                var ap = GetAppearances(rendered, GetWidget(rendered, name));
                Assert.IsTrue(ap.ContainsKey((PDFName)"N"), name + " has a normal appearance");
                Assert.IsFalse(ap.ContainsKey((PDFName)"R"), name + " has no rollover appearance");
                Assert.IsFalse(ap.ContainsKey((PDFName)"D"), name + " has no down appearance");
            }
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_08_PasswordShowsBulletsAndIsNotStored()
        {
            //PDF 32000 Table 228 - a password is shown in an unreadable form, never as its value
            var rendered = Render("", "<input type='password' name='pwd' value='secret' />", "FieldStates_08_Password.pdf");

            var widget = GetWidget(rendered, "pwd");
            widget.TryGetValue("Ff", out var flags);
            Assert.AreEqual(8192L, ((PDFNumber)flags).Value & 8192L, "The Password flag");

            var ap = GetAppearances(rendered, widget);
            Assert.IsTrue(ap.TryGetValue("N", out var normal), "A normal appearance");
            var content = AssertAppearanceStream(rendered, normal, "The normal appearance");

            Assert.IsFalse(DrawsText(content, "secret"), "The value is not drawn: " + content);
            //six bullets - 0x95 in the WinAnsi encoding of the standard fonts
            Assert.IsTrue(content.Contains("<959595959595") || content.Contains("(\u0095\u0095\u0095\u0095\u0095\u0095"), "A bullet for each character: " + content);

            //and the value is not stored in the file at all
            Assert.IsFalse(widget.ContainsKey((PDFName)"V"), "No /V for a password");
            Assert.IsFalse(widget.ContainsKey((PDFName)"DV"), "No /DV for a password");
            Assert.IsFalse(Encoding.Latin1.GetString(rendered.FileData).Contains("secret"), "The password is nowhere in the (uncompressed) file");
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_02_TextAreaHasItsOwnAppearance()
        {
            var rendered = Render("", "<textarea name='notes' rows='3' cols='20'>Some notes</textarea>", "FieldStates_02_TextArea.pdf");

            var ap = GetAppearances(rendered, GetWidget(rendered, "notes"));
            Assert.IsTrue(ap.TryGetValue("N", out var normal), "A normal appearance");
            var content = AssertAppearanceStream(rendered, normal, "The normal appearance");
            Assert.IsTrue(DrawsText(content, "Some notes"), "It draws the value: " + content);

            AssertNeedAppearancesFalse(rendered);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_09_TextAreaKeepsItsTextAsWritten()
        {
            //as HTML - only the line break straight after the tag is dropped; leading spaces, runs of spaces and line
            //breaks are kept in the value and drawn (white-space: pre-wrap)
            var rendered = Render("textarea { font-family: Courier; font-size: 10pt; }",
                "<textarea name='notes' rows='4' cols='30'>\n    indented first\n  second   spaced\nthird</textarea>",
                "FieldStates_09_TextAreaWhitespace.pdf");

            var widget = GetWidget(rendered, "notes");
            Assert.IsTrue(widget.TryGetValue("V", out var value), "A value");
            Assert.AreEqual("    indented first\n  second   spaced\nthird", ((PDFString)value).Value);

            var ap = GetAppearances(rendered, widget);
            Assert.IsTrue(ap.TryGetValue("N", out var normal), "A normal appearance");
            var content = AssertAppearanceStream(rendered, normal, "The normal appearance");
            foreach (var line in new[] { "    indented first", "  second   spaced", "third" })
                Assert.IsTrue(DrawsText(content, line), "Draws '" + line + "' as a line: " + content);
            Assert.IsFalse(DrawsText(content, "indented first second"), "The first line break is kept: " + content);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_03_SelectHasItsOwnAppearance()
        {
            var rendered = Render("", "<select name='fruit'><option value='a'>Apple</option><option value='b' selected='selected'>Banana</option></select>",
                "FieldStates_03_Select.pdf");

            var ap = GetAppearances(rendered, GetWidget(rendered, "fruit"));
            Assert.IsTrue(ap.TryGetValue("N", out var normal), "A normal appearance");
            var content = AssertAppearanceStream(rendered, normal, "The normal appearance");
            Assert.IsTrue(DrawsText(content, "Banana"), "It draws the selected option: " + content);

            AssertNeedAppearancesFalse(rendered);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_04_CheckboxHasAnAppearanceForEachState()
        {
            var rendered = Render("", "<input type='checkbox' name='agree' value='yes' checked='checked' />" +
                                      "<input type='checkbox' name='other' value='maybe' />", "FieldStates_04_Checkbox.pdf");

            foreach (var (name, onState, isChecked) in new[] { ("agree", "yes", true), ("other", "maybe", false) })
            {
                var widget = GetWidget(rendered, name);
                var ap = GetAppearances(rendered, widget);
                Assert.IsTrue(ap.TryGetValue("N", out var normalEntry), "A normal appearance for " + name);

                var normal = GetDictionary(rendered.Reader, normalEntry);
                Assert.IsTrue(normal.TryGetValue("Off", out var off), name + " has an Off appearance");
                Assert.IsTrue(normal.TryGetValue(onState, out var on), name + " has an appearance for its on value " + onState);
                AssertAppearanceStream(rendered, off, name + " Off");
                AssertAppearanceStream(rendered, on, name + " " + onState);
                Assert.AreNotEqual(RefNumber(off), RefNumber(on), name + " has different streams for on and off");

                widget.TryGetValue("AS", out var state);
                Assert.AreEqual(isChecked ? onState : "Off", (state as PDFName)?.Value, name + " shows its current state");
            }

            AssertNeedAppearancesFalse(rendered);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_05_RadiosHaveAnAppearanceForEachState()
        {
            var rendered = Render("", "<input type='radio' name='size' value='S' /><input type='radio' name='size' value='L' checked='checked' />",
                "FieldStates_05_Radio.pdf");

            Assert.AreEqual(2, rendered.Widgets.Count, "One widget for each radio");
            var states = new List<string>();
            foreach (var widget in rendered.Widgets)
            {
                var ap = GetAppearances(rendered, widget);
                Assert.IsTrue(ap.TryGetValue("N", out var normalEntry), "A normal appearance");
                var normal = GetDictionary(rendered.Reader, normalEntry);

                Assert.IsTrue(normal.TryGetValue("Off", out var off), "An Off appearance");
                AssertAppearanceStream(rendered, off, "Off");

                var onName = normal.Keys.Select(k => k.Value).Single(k => k != "Off");
                AssertAppearanceStream(rendered, normal[onName], onName);

                widget.TryGetValue("AS", out var state);
                states.Add(onName + "=" + (state as PDFName)?.Value);
            }

            CollectionAssert.AreEquivalent(new[] { "S=Off", "L=L" }, states, "Each radio has its own on value, and only the checked one is on");
            AssertNeedAppearancesFalse(rendered);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_06_ButtonHasSeparateNormalRolloverAndDownAppearances()
        {
            var rendered = Render("button:hover { background-color: #ff0000; } button:active { background-color: #0000ff; }",
                "<form action='https://example.com/submit'><button name='go'>Go</button></form>", "FieldStates_06_Button.pdf");

            var ap = GetAppearances(rendered, GetWidget(rendered, "go"));
            Assert.IsTrue(ap.TryGetValue("N", out var normal), "A normal appearance");
            Assert.IsTrue(ap.TryGetValue("R", out var rollover), "A rollover appearance, from :hover");
            Assert.IsTrue(ap.TryGetValue("D", out var down), "A down appearance, from :active");

            var n = AssertAppearanceStream(rendered, normal, "Normal");
            var r = AssertAppearanceStream(rendered, rollover, "Rollover");
            var d = AssertAppearanceStream(rendered, down, "Down");

            Assert.AreEqual(3, new[] { RefNumber(normal), RefNumber(rollover), RefNumber(down) }.Distinct().Count(), "Each state is its own stream");
            Assert.IsTrue(r.Contains("1.0000 0.0000 0.0000 rg") || r.Contains("1 0 0 rg"), "The rollover fills with the :hover red: " + r);
            Assert.IsTrue(d.Contains("0.0000 0.0000 1.0000 rg") || d.Contains("0 0 1 rg"), "The down state fills with the :active blue: " + d);
            Assert.IsFalse(n.Contains("1.0000 0.0000 0.0000 rg"), "The normal state is not red");

            AssertNeedAppearancesFalse(rendered);
        }

        [TestMethod()]
        [TestCategory(TestCategory)]
        public void FieldStates_07_SubmitInputHasItsOwnAppearances()
        {
            var rendered = Render("", "<form action='https://example.com/submit'><input type='submit' name='send' value='Send' /></form>",
                "FieldStates_07_Submit.pdf");

            var ap = GetAppearances(rendered, GetWidget(rendered, "send"));
            Assert.IsTrue(ap.TryGetValue("N", out var normal), "A normal appearance");
            var content = AssertAppearanceStream(rendered, normal, "The normal appearance");
            Assert.IsTrue(DrawsText(content, "Send"), "It draws the caption: " + content);

            foreach (var state in new[] { "R", "D" })
            {
                Assert.IsTrue(ap.TryGetValue(state, out var entry), "A " + state + " appearance");
                AssertAppearanceStream(rendered, entry, state);
            }

            AssertNeedAppearancesFalse(rendered);
        }
    }
}
