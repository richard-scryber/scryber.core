using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Scryber.PDF;
using Scryber.PDF.Resources;

namespace Scryber.Core.UnitTests.Drawing
{
    /// <summary>
    /// A simple font declares an encoding, and the bytes written into the content stream have to
    /// be codes in that encoding. A font that only had a MacRoman subtable beside its Windows one
    /// was declared /MacRomanEncoding while its text was written in another encoding entirely, so
    /// every accented letter selected the wrong glyph and the curly quotes and dashes came out as
    /// '?'. A font carrying a Windows Unicode subtable is now written as /WinAnsiEncoding instead.
    /// </summary>
    /// <remarks>
    /// The assertions are on the bytes the writer produces, not on what RegisterGlyphs returns:
    /// the shown string goes through PDFEncoding.WinAnsiEncoding on its way into the content
    /// stream, and the bytes are what a viewer reads against the declared encoding. Checking the
    /// returned string alone once let a double conversion through, where every character in
    /// 0x80 to 0x9F was written as '?'.
    /// </remarks>
    [TestClass()]
    public class FontWidthsWinAnsi_Test
    {
        private const int FirstChar = 0;
        private const int LastChar = 255;

        public TestContext TestContext { get; set; }

        private static PDFWinAnsiFontWidths GetWidths()
        {
            return new PDFWinAnsiFontWidths(FirstChar, LastChar,
                Enumerable.Repeat(500, (LastChar - FirstChar) + 1),
                Scryber.OpenType.SubTables.CMapEncoding.WindowsUnicode);
        }

        /// <summary>
        /// The bytes the writer puts into the content stream for a run of text in this font.
        /// </summary>
        private static byte[] Written(PDFWinAnsiFontWidths widths, string text)
        {
            return PDFEncoding.WinAnsiEncoding.GetBytes(widths.RegisterGlyphs(text));
        }

        private static string Hex(byte[] bytes)
        {
            return BitConverter.ToString(bytes);
        }

        [TestMethod()]
        public void Writes_AsciiAsItself()
        {
            var widths = GetWidths();
            var text = "The quick brown fox, 0123456789.";

            CollectionAssert.AreEqual(text.Select(c => (byte)c).ToArray(), Written(widths, text),
                "ASCII is the same in every one of these encodings");
        }

        /// <summary>
        /// CP1252 and Latin-1 agree from 0xA0 up, so those characters are written as their own code.
        /// </summary>
        [TestMethod()]
        public void Writes_TheLatin1RangeAsItsOwnCode()
        {
            var widths = GetWidths();

            AssertWrites(widths, "é", 0xE9, "an e acute");
            AssertWrites(widths, "£", 0xA3, "a pound sign");
            AssertWrites(widths, "ÿ", 0xFF, "a y diaeresis");
        }

        /// <summary>
        /// The range the whole fix is about. These characters sit well above 0xFF in Unicode, so
        /// before this they fell outside the widths range and came out as '?'.
        /// </summary>
        [TestMethod()]
        public void Writes_TheCP1252PunctuationRangeAsItsCodes()
        {
            var widths = GetWidths();

            AssertWrites(widths, "€", 0x80, "a euro sign");
            AssertWrites(widths, "…", 0x85, "an ellipsis");
            AssertWrites(widths, "‘", 0x91, "a left single quote");
            AssertWrites(widths, "’", 0x92, "a right single quote");
            AssertWrites(widths, "“", 0x93, "a left double quote");
            AssertWrites(widths, "”", 0x94, "a right double quote");
            AssertWrites(widths, "•", 0x95, "a bullet");
            AssertWrites(widths, "–", 0x96, "an en dash");
            AssertWrites(widths, "—", 0x97, "an em dash");
            AssertWrites(widths, "™", 0x99, "a trade mark sign");
        }

        private static void AssertWrites(PDFWinAnsiFontWidths widths, string character, int code,
            string named)
        {
            Assert.AreEqual(Hex(new[] { (byte)code }), Hex(Written(widths, character)),
                "CP1252 puts " + named + " at 0x" + code.ToString("X2"));
        }

        [TestMethod()]
        public void Writes_EveryCharacterOfALongerRun()
        {
            var widths = GetWidths();

            //Don't "stop" - ever, written with the curly quotes and the en dash a word processor
            //would have put there.
            var run = "Don’t “stop” – ever";
            byte[] expected =
            {
                (byte)'D', (byte)'o', (byte)'n', 0x92, (byte)'t', (byte)' ', 0x93, (byte)'s',
                (byte)'t', (byte)'o', (byte)'p', 0x94, (byte)' ', 0x96, (byte)' ', (byte)'e',
                (byte)'v', (byte)'e', (byte)'r'
            };

            Assert.AreEqual(Hex(expected), Hex(Written(widths, run)),
                "Every character in the run is written as its CP1252 code, in place");
        }

        /// <summary>
        /// A character CP1252 cannot represent still falls back to the missing glyph.
        /// </summary>
        [TestMethod()]
        public void Writes_WhatTheEncodingCannotHoldAsAQuestionMark()
        {
            var widths = GetWidths();

            Assert.AreEqual("?", widths.RegisterGlyphs("中"),
                "A CJK character has no CP1252 code");
            Assert.AreEqual("a?b", widths.RegisterGlyphs("a中b"),
                "Only the character out of range is replaced");
            Assert.AreEqual("?", widths.RegisterGlyphs("\u0080"),
                "A C1 control code is not a character CP1252 can write, as it uses 0x80 for the euro");
        }

        /// <summary>
        /// A font whose widths stop short of a code cannot show that character, even when CP1252
        /// has a code for it.
        /// </summary>
        [TestMethod()]
        public void RegisterGlyph_ChecksTheCodeAgainstTheFontsRange()
        {
            var widths = new PDFWinAnsiFontWidths(32, 0x7E,
                Enumerable.Repeat(500, (0x7E - 32) + 1),
                Scryber.OpenType.SubTables.CMapEncoding.WindowsUnicode);

            Assert.AreEqual('A', widths.RegisterGlyph('A'), "0x41 is within the widths");
            Assert.AreEqual('?', widths.RegisterGlyph('’'), "0x92 is past the last character");
            Assert.AreEqual('?', widths.RegisterGlyph('é'), "0xE9 is past the last character");
        }

        /// <summary>
        /// The lookup the widths array is indexed by when the font is loaded.
        /// </summary>
        [TestMethod()]
        public void GetCharacterForCode_ReturnsTheCharacterTheEncodingAssigns()
        {
            Assert.AreEqual('A', PDFWinAnsiFontWidths.GetCharacterForCode(0x41),
                "ASCII is its own code");
            Assert.AreEqual('é', PDFWinAnsiFontWidths.GetCharacterForCode(0xE9),
                "e acute is its own code, as everything from 0xA0 up is");
            Assert.AreEqual('’', PDFWinAnsiFontWidths.GetCharacterForCode(0x92),
                "0x92 is a right single quote");
            Assert.AreEqual('€', PDFWinAnsiFontWidths.GetCharacterForCode(0x80),
                "0x80 is a euro sign");
        }

        [TestMethod()]
        public void GetCharacterForCode_ReturnsNothingForAnUnassignedCode()
        {
            //CP1252 leaves these five codes undefined.
            foreach (var code in new[] { 0x81, 0x8D, 0x8F, 0x90, 0x9D })
            {
                Assert.AreEqual('\0', PDFWinAnsiFontWidths.GetCharacterForCode(code),
                    "0x" + code.ToString("X2") + " is not assigned by CP1252");
            }

            Assert.AreEqual('\0', PDFWinAnsiFontWidths.GetCharacterForCode(256),
                "A code beyond a single byte is not assigned");
            Assert.AreEqual('\0', PDFWinAnsiFontWidths.GetCharacterForCode(-1),
                "A negative code is not assigned");
        }

        /// <summary>
        /// Every code the encoding assigns has to come back out of the writer as the same code, or
        /// the widths array, which is indexed by code, and the content stream would disagree about
        /// which glyph a code selects.
        /// </summary>
        [TestMethod()]
        public void EveryAssignedCodeIsWrittenAsItself()
        {
            var widths = GetWidths();

            for (var code = FirstChar; code <= LastChar; code++)
            {
                var c = PDFWinAnsiFontWidths.GetCharacterForCode(code);

                if (c == '\0')
                    continue;

                var written = Written(widths, c.ToString());

                Assert.AreEqual(1, written.Length, "0x" + code.ToString("X2") + " was not written as one byte");
                Assert.AreEqual(code, (int)written[0], "0x" + code.ToString("X2") + " did not round trip");
            }
        }
    }
}
