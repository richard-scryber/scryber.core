using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.Components;
using Scryber.Logging;
using Scryber.PDF.Layout;

namespace Scryber.UnitLayouts
{
    /// <summary>
    /// Loads and lays out the table-split cases in Content/HTML/TableSplit (written by Plans/chrome/make_cases.py),
    /// and compares what is visible with the Chrome reference for the same case (Content/HTML/TableSplit/Chrome).
    /// See Plans/TableRowSplit.md.
    /// </summary>
    public static class TableSplitCases
    {
        public const string Folder = "Content/HTML/TableSplit";

        /// <summary>The bottom margin every case uses (@page margin: 20pt).</summary>
        public const double PageMargin = 20.0;

        /// <summary>
        /// One entry in manifest.json.
        /// </summary>
        public class CaseInfo
        {
            public string Name { get; set; }
            public string Group { get; set; }
            public bool Chrome { get; set; }
            public string Why { get; set; }
            public bool Bound { get; set; }
        }

        /// <summary>
        /// A piece of text Scryber laid out, with the page it is on and its top and bottom on that page.
        /// </summary>
        public class PlacedText
        {
            public string Text { get; set; }
            public int PageIndex { get; set; }
            public double Top { get; set; }
            public double Bottom { get; set; }
            public bool Visible { get; set; }

            /// <summary>True if the text is split over more than one page, so its words cannot each be given a page.</summary>
            public bool SpansPages { get; set; }
        }

        /// <summary>
        /// The result of laying out a case.
        /// </summary>
        public class CaseResult
        {
            public string Name { get; set; }
            public PDFLayoutDocument Layout { get; set; }
            public List<PlacedText> Texts { get; set; }
            public List<CollectorTraceLogEntry> Warnings { get; set; }
            public Exception Error { get; set; }

            /// <summary>The tokens of every piece of text in the document, laid out or not. Text Chrome shows that is
            /// not here (inside an SVG image, or two runs read as one word) cannot be checked, so is not counted as lost.</summary>
            public HashSet<string> AllTextTokens { get; } = new HashSet<string>();

            /// <summary>The tokens Chrome shows that are text in this document, but are not visible in Scryber's layout.</summary>
            public HashSet<string> LostTokens(List<ChromePage> chrome)
            {
                var lost = ChromeTokens(chrome);
                lost.IntersectWith(this.AllTextTokens);
                lost.ExceptWith(this.VisibleTokens());
                return lost;
            }

            public int PageCount { get { return null == Layout ? 0 : Layout.AllPages.Count; } }

            /// <summary>Warnings written by the layout engine that content is clipped or lost.</summary>
            public IEnumerable<CollectorTraceLogEntry> LostContentWarnings
            {
                get { return this.Warnings.Where(w => w.Category == Scryber.PDF.Layout.LayoutEngineBase.LostContentLogCategory); }
            }

            public HashSet<string> VisibleTokens()
            {
                var all = new HashSet<string>();
                foreach (var t in this.Texts.Where(t => t.Visible))
                    all.UnionWith(Tokens(t.Text));
                return all;
            }
        }

        private static List<CaseInfo> _manifest;

        public static List<CaseInfo> Manifest
        {
            get
            {
                if (null == _manifest)
                {
                    var path = DocStreams.AssertGetTemplatePath(Folder + "/manifest.json");
                    _manifest = JsonSerializer.Deserialize<List<CaseInfo>>(File.ReadAllText(path), new JsonSerializerOptions() { PropertyNameCaseInsensitive = true });
                }
                return _manifest;
            }
        }

        public static CaseInfo Get(string name)
        {
            var found = Manifest.FirstOrDefault(c => c.Name == name);
            Assert.IsNotNull(found, "The case " + name + " is not in the manifest - run Plans/chrome/make_cases.py");
            return found;
        }

        /// <summary>
        /// Parses, binds and lays out the case, writing the PDF to the test output folder.
        /// Exceptions are caught and returned on the result, so callers can assert on them.
        /// </summary>
        public static CaseResult Run(string name, Action<Document> inspect = null)
        {
            var info = Get(name);
            var htmlPath = DocStreams.AssertGetTemplatePath(Folder + "/" + info.Group + "/" + name + ".html");
            var result = new CaseResult() { Name = name, Texts = new List<PlacedText>(), Warnings = new List<CollectorTraceLogEntry>() };
            var log = new CollectorTraceLog(TraceRecordLevel.Warnings, "TableSplit", true);

            try
            {
                using (var doc = Document.ParseDocument(htmlPath))
                {
                    ((IParsedDocument)doc).SetTraceLog(log);

                    if (info.Bound)
                    {
                        var modelPath = System.IO.Path.ChangeExtension(htmlPath, ".json");
                        doc.Params["model"] = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(modelPath));
                    }

                    doc.LayoutComplete += (sender, args) => result.Layout = args.Context.GetLayout<PDFLayoutDocument>();

                    using (var stream = DocStreams.GetOutputStream("TableSplit_" + name + ".pdf"))
                        doc.SaveAsPDF(stream);

                    CollectTexts(doc, result);
                    inspect?.Invoke(doc);
                }
            }
            catch (Exception ex)
            {
                result.Error = ex;
            }

            result.Warnings.AddRange(log.Where(e => e.Level >= TraceLevel.Warning));
            return result;
        }

        private static void CollectTexts(IComponent component, CaseResult result)
        {
            if (component is TextLiteral literal && !string.IsNullOrWhiteSpace(literal.Text))
            {
                result.AllTextTokens.UnionWith(Tokens(literal.Text));
                ComponentArrangement arrange = literal.GetFirstArrangement();
                var spans = (arrange as ComponentMultiArrangement)?.NextArrangement != null;
                while (null != arrange)
                {
                    var top = arrange.RenderBounds.Y.PointsValue;
                    var bottom = top + arrange.RenderBounds.Height.PointsValue;
                    var pageIndex = arrange.PageIndex;
                    var visible = false;

                    if (null != result.Layout && pageIndex >= 0 && pageIndex < result.Layout.AllPages.Count)
                    {
                        //visible if it starts on the page, above the bottom margin (with a point to spare for rounding)
                        var limit = result.Layout.AllPages[pageIndex].Size.Height.PointsValue - PageMargin + 1.0;
                        visible = top >= 0 && top < limit;
                    }

                    result.Texts.Add(new PlacedText() { Text = literal.Text.Trim(), PageIndex = pageIndex, Top = top, Bottom = bottom, Visible = visible, SpansPages = spans });
                    arrange = (arrange as ComponentMultiArrangement)?.NextArrangement;
                }
            }

            if (component is IContainerComponent container && container.HasContent)
            {
                foreach (var child in container.Content)
                    CollectTexts(child, result);
            }
        }

        /// <summary>
        /// The tokens in a piece of text, as both sides are compared: a number with the word before it is one
        /// token ("Mid 45"), so a missing numbered line is seen even when its words appear elsewhere.
        /// </summary>
        public static IEnumerable<string> Tokens(string text)
        {
            var words = text.Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length; i++)
            {
                var word = words[i];
                if (Regex.IsMatch(word, @"^\d+\.?$"))
                {
                    if (i > 0)
                        yield return words[i - 1] + " " + word.TrimEnd('.');
                }
                else
                    yield return word;
            }
        }

        /// <summary>
        /// One page of a Chrome reference.
        /// </summary>
        public class ChromePage
        {
            public int Page { get; set; }
            public double Height { get; set; }
            public List<ChromeLine> Lines { get; set; }
        }

        public class ChromeLine
        {
            public string T { get; set; }
            public double X { get; set; }
            public double Y { get; set; }
            public double H { get; set; }
        }

        public static List<ChromePage> Chrome(string name)
        {
            var path = DocStreams.AssertGetTemplatePath(Folder + "/Chrome/" + name + ".json");
            return JsonSerializer.Deserialize<List<ChromePage>>(File.ReadAllText(path), new JsonSerializerOptions() { PropertyNameCaseInsensitive = true });
        }

        public static HashSet<string> ChromeTokens(List<ChromePage> pages)
        {
            var all = new HashSet<string>();
            foreach (var page in pages)
                foreach (var line in page.Lines)
                    all.UnionWith(Tokens(line.T));
            return all;
        }

        /// <summary>
        /// Every case name, for data-driven tests.
        /// </summary>
        public static IEnumerable<object[]> AllCases
        {
            get { return Manifest.Select(c => new object[] { c.Name }); }
        }

        /// <summary>
        /// Every case with a Chrome reference, for data-driven tests.
        /// </summary>
        public static IEnumerable<object[]> ChromeCases
        {
            get { return Manifest.Where(c => c.Chrome).Select(c => new object[] { c.Name }); }
        }

        /// <summary>
        /// Asserts that every numbered line (and word) Chrome shows is visible in Scryber's layout.
        /// </summary>
        public static void AssertNothingLost(CaseResult result)
        {
            Assert.IsNull(result.Error, result.Name + " threw: " + result.Error?.Message);
            var lost = result.LostTokens(Chrome(result.Name));
            Assert.AreEqual(0, lost.Count, result.Name + " lost content that Chrome shows: " + string.Join(", ", lost.Take(10)));
        }

        /// <summary>
        /// Asserts that each numbered line is on the same page as in Chrome. A line that is first or last on its
        /// Chrome page may be one page either side, as the two engines' line positions differ by a point or two.
        /// </summary>
        public static void AssertSamePages(CaseResult result)
        {
            var chrome = Chrome(result.Name);
            Assert.AreEqual(chrome.Count, result.PageCount, result.Name + " should have as many pages as Chrome");

            var scryberPage = new Dictionary<string, int>();
            foreach (var text in result.Texts.Where(t => t.Visible && !t.SpansPages))
                foreach (var token in Tokens(text.Text).Where(t => t.Contains(' ')))
                    if (!scryberPage.ContainsKey(token))
                        scryberPage[token] = text.PageIndex;

            foreach (var page in chrome)
            {
                for (var i = 0; i < page.Lines.Count; i++)
                {
                    var boundary = i == 0 || i == page.Lines.Count - 1;
                    foreach (var token in Tokens(page.Lines[i].T).Where(t => t.Contains(' ')))
                    {
                        if (!scryberPage.TryGetValue(token, out var actual))
                            continue; //a lost line is AssertNothingLost's job
                        var expected = page.Page - 1;
                        if (boundary)
                            Assert.IsTrue(Math.Abs(actual - expected) <= 1, result.Name + ": '" + token + "' is on page " + (actual + 1) + ", Chrome has it on page " + page.Page);
                        else
                            Assert.AreEqual(expected, actual, result.Name + ": '" + token + "' should be on page " + page.Page + " as in Chrome");
                    }
                }
            }
        }
    }
}
