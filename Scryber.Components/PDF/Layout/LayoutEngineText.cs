/*  Copyright 2012 PerceiveIT Limited
 *  This file is part of the Scryber library.
 *
 *  You can redistribute Scryber and/or modify 
 *  it under the terms of the GNU Lesser General Public License as published by
 *  the Free Software Foundation, either version 3 of the License, or
 *  (at your option) any later version.
 * 
 *  Scryber is distributed in the hope that it will be useful,
 *  but WITHOUT ANY WARRANTY; without even the implied warranty of
 *  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
 *  GNU Lesser General Public License for more details.
 * 
 *  You should have received a copy of the GNU Lesser General Public License
 *  along with Scryber source code in the COPYING.txt file.  If not, see <http://www.gnu.org/licenses/>.
 * 
 */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Scryber.Styles;
using Scryber.Text;
using Scryber.PDF.Resources;
using Scryber.Drawing;
using Scryber.PDF.Graphics;
using Scryber.Components;

namespace Scryber.PDF.Layout
{
    /// <summary>
    /// Layout engine for text.
    /// </summary>
    public class LayoutEngineText : IPDFLayoutEngine
    {

        private const string LOG_CATEGORY = "Text Layout Engine";

        //
        // properties
        //

        #region public PDFLayoutContext Context{ get;}

        private PDFLayoutContext _ctx;

        /// <summary>
        /// Gets the current layout context
        /// </summary>
        public PDFLayoutContext Context
        {
            get { return this._ctx; }
        }

        #endregion

        #region public IPDFTextComponent TextComponent {get;}

        private ITextComponent _txt;

        /// <summary>
        /// Gets the text component that this engine is laying out the text for
        /// </summary>
        public ITextComponent TextComponent
        {
            get { return _txt; }
        }

        #endregion

        #region PDFFontResource FontRsrc {get;}

        private PDFFontResource _frsrc;

        /// <summary>
        /// Gets the font resource used for this text component
        /// </summary>
        public PDFFontResource FontRsrc
        {
            get;
            private set;
        }

        #endregion

        #region public PDFStyle FullStyle {get; protected set;}

        private Style _fullstyle;

        /// <summary>
        /// Gets the full style associated with this text component
        /// </summary>
        public Style FullStyle
        {
            get { return _fullstyle; }
            protected set { _fullstyle = value; }
        }

        #endregion;

        #region public PDFPositionOptions Position {get; protected set;}

        private PDFPositionOptions _posopts;
        /// <summary>
        /// Gets the position options for the text layout.
        /// Inheritors can set the value.
        /// </summary>
        public PDFPositionOptions Position
        {
            get { return _posopts; }
            protected set { _posopts = value; }
        }

        #endregion

        #region public PDFTextRenderOptions TextRender {get; protected set;}

        private PDFTextRenderOptions _textopts;
        /// <summary>
        /// Gets the text rendering options (font, size, etc) for this components layout.
        /// Inheritors can set the value.
        /// </summary>
        public PDFTextRenderOptions TextRenderOptions
        {
            get { return _textopts; }
            protected set { _textopts = value; }
        }

        #endregion

        #region public PDFTextReader Reader {get; protected set;}

        private PDFTextReader _reader;

        /// <summary>
        /// Gets the current text reader associated with this layout engine
        /// Inheritors can set the value.
        /// </summary>
        public PDFTextReader Reader
        {
            get { return _reader; }
            protected set { _reader = value; }
        }

        #endregion

        #region public IPDFLayoutEngine Parent {get;}

        private IPDFLayoutEngine _par;

        /// <summary>
        /// Gets the parent engine of this instance
        /// </summary>
        public IPDFLayoutEngine ParentEngine
        {
            get { return this._par; }
        }

        #endregion

        #region public PDFLayoutLine CurrentLine {get;}

        private PDFLayoutLine _currline;

        /// <summary>
        /// Gets or sets the current line that we are laying out text to.
        /// </summary>
        public PDFLayoutLine CurrentLine
        {
            get { return this._currline; }
            protected set { _currline = value; }
        }

        #endregion

        #region public PDFTextRunBegin BeginningRun {get;protected set;}

        private PDFTextRunBegin _begrun;

        /// <summary>
        /// Gets the beginning run for this text component. Holds the style and positioning info and a list of lines.
        /// </summary>
        public PDFTextRunBegin BeginningRun
        {
            get { return this._begrun; }
            protected set { this._begrun = value; }
        }

        #endregion

        #region public bool ContinueLayout {get;}

        /// <summary>
        /// If this engine should stop laying out the text then this should be set to true.
        /// </summary>
        public bool ContinueLayout
        {
            get;
            set;
        }

        #endregion

        #region public PDFUnit CurrentLineInset

        /// <summary>
        /// Gets or sets this inset of the current line in comparison to the containing region.
        /// </summary>
        public Unit CurrentLineInset
        {
            get;
            set;
        }

        #endregion

        //
        // ctor
        //

        #region public PDFTextLayoutEngine(IPDFTextComponent component, IPDFLayoutEngine parent)

        public LayoutEngineText(ITextComponent component, IPDFLayoutEngine parent)
        {
            if (null == component)
                throw new ArgumentNullException("component");
            this._txt = component;
            this._par = parent;
        }

        #endregion

        
        //
        // layout methods
        //

        #region public void Layout(PDFLayoutContext context, Styles.PDFStyle fullstyle)

        /// <summary>
        /// Measures and lay's out the TextComponent that this engine references.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="fullstyle"></param>
        public void Layout(PDFLayoutContext context, Styles.Style fullstyle)
        {
            if (null == context)
                throw new ArgumentNullException("context");
            if (null == fullstyle)
                throw new ArgumentNullException("fullstyle");


            this._ctx = context;
            this._fullstyle = fullstyle;

            this._reader = this.TextComponent.CreateReader(context, fullstyle);

            if(null == this._reader)
            {
                if (context.ShouldLogDebug)
                {
                    if (this.TextComponent is Whitespace)
                        context.TraceLog.Add(TraceLevel.Debug, "Layout", "Skipping the layout of the whitespace " + this.TextComponent.ID + " as it's reader is null - not preformatted text");
                    else
                        context.TraceLog.Add(TraceLevel.Debug, "Layout", "Skipping the layout of the text component " + this.TextComponent.ID + " as it's reader is null");
                }
                //nothing to layout, so return 
                return;
            }


            this._posopts = fullstyle.CreatePostionOptions(this.Context.PositionDepth > 0);
            this._textopts = fullstyle.CreateTextOptions();

            if (this._posopts.DisplayMode == DisplayMode.Invisible)
            {
                if (context.ShouldLogDebug)
                    context.TraceLog.Add(TraceLevel.Debug, "Layout", "Skipping the layout of the text component " + this.TextComponent.ID + " as it is invisible");
                return;
            }

            this._frsrc = ((Document)context.Document).GetFontResource(this.TextRenderOptions.Font, true);

            this.Context.PerformanceMonitor.Begin(PerformanceMonitorType.Text_Layout);

            

            this.ContinueLayout = true;
            this.DoLayoutText();
            

            this.Context.PerformanceMonitor.End(PerformanceMonitorType.Text_Layout);

        }

        #endregion

        #region protected virtual void DoLayoutText()

        /// <summary>
        /// Performs the actual layout of the text by looping through each part of the text reader and 
        /// performing the required operation, based on the OpType.
        /// </summary>
        protected virtual void DoLayoutText()
        {
            if (!this.StartText())
                return;

            Unit lastwidth = Unit.Zero;
            int index = 0;
            this._atWordStart = this.IsAtWordStartOnCurrentLine();
            while (this.Reader.Read())
            {
                switch (this.Reader.OpType)
                {
                    case PDFTextOpType.None:
                        //Do Nothing
                        break;

                    case PDFTextOpType.LineBreak:
                        this.AddHardReturn(lastwidth);
                        lastwidth = Unit.Zero;
                        break;

                    case PDFTextOpType.TextContent:
                        string chars = (this.Reader.Value as PDFTextDrawOp).Characters;
                        chars = this.ApplyTextTransform(chars);
                        if (index == 0)
                            chars = OptionallyRemoveWhiteSpaceInLayout(chars);
                        if (!string.IsNullOrEmpty(chars))
                            lastwidth = this.AddCharacters(chars);
                        break;

                    case PDFTextOpType.Proxy:
                        lastwidth = this.AddProxyCharacters(this.Reader.Value as PDFTextProxyOp);
                        break;

                    case PDFTextOpType.StyleStart:
                    case PDFTextOpType.StyleEnd:
                    case PDFTextOpType.ClassStart:
                    case PDFTextOpType.ClassEnd:
                    case PDFTextOpType.BeginBlock:
                    case PDFTextOpType.EndBlock:
                    case PDFTextOpType.Unknown:
                    default:
                        throw new PDFLayoutException(String.Format(Errors.TextOptionTypeIsNotSupported, this.Reader.OpType));
                }
                index++;
                if (!this.ContinueLayout)
                    break;
            }
            this.EndText();
        }

        #endregion

        #region protected virtual void StartText()

        /// <summary>
        /// We need to start the text
        /// </summary>
        protected virtual bool StartText()
        {
            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Begin(TraceLevel.Verbose, LOG_CATEGORY, "Starting the layout of text component " + this.TextComponent.ID);
            bool started;
            PDFLayoutLine line = this.EnsureFirstLineAvailable(out started);
            if (null == line)
            {
                this.ContinueLayout = false;
                return false;
            }

            this.CurrentLine = line;

            this.Context.Graphics.SetCurrentFont(this.TextRenderOptions.Font);
            var metrics = this.Context.Graphics.GetCurrentFontMetrics();

            Unit inset = Unit.Zero;
            if (line.HasInlineContent)
                inset = line.Width;
            else if (this.TextRenderOptions.FirstLineInset.HasValue && (this.Position.DisplayMode != DisplayMode.Inline || started))
            {
                //A negative (hanging) indent is only for the first line, so text that starts after a line break begins at the edge
                bool afterLineBreak = started && line.Region.Contents.Count > 1;
                if (this.TextRenderOptions.FirstLineInset.Value > Unit.Zero || !afterLineBreak)
                    inset += this.TextRenderOptions.FirstLineInset.Value;

                //A negative inset also needs the spacer, so the following lines are offset back to the edge of the content
                if (inset != Unit.Zero)
                {
                    PDFTextRunSpacer spacer = new PDFTextRunSpacer(inset, 1, line, null, null);
                    line.AddRun(spacer);
                }
            }

            PDFTextRunBegin begin = new PDFTextRunBegin(this.TextRenderOptions, this.CurrentLine, this.TextComponent);
            begin.LineInset = inset;

            this.CurrentLine.AddRun(begin);
            begin.SetOffsetY(this.CurrentLine.OffsetY);


            this.CurrentLineInset = inset;
            this.BeginningRun = begin;

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.End(TraceLevel.Verbose, LOG_CATEGORY, "Completed the layout of text component " + this.TextComponent.ID);
            else if (this.Context.ShouldLogVerbose)
                this.Context.TraceLog.Add(TraceLevel.Verbose, LOG_CATEGORY, "Laid out text component " + this.TextComponent.ID);

            if ((this.TextRenderOptions.InlinePadding.HasValue &&
                 this.TextRenderOptions.InlinePadding.Value.Left > Unit.Zero))
            {
                var index = this.CurrentLine.Runs.IndexOf(begin);
                index--;
                if (index >= 0 && this.CurrentLine.Runs[index] is PDFLayoutInlineBegin)
                {
                    var spacer = new PDFTextRunSpacer(this.TextRenderOptions.InlinePadding.Value.Left, 0,
                        this.CurrentLine, this.TextComponent, null);
                    this.CurrentLine.AddRun(spacer);
                    //this.CurrentLineInset += spacer.Width;
                    this.BeginningRun.LineInset += spacer.Width;
                }
            }
            
            //Check for inline padding on the left and if so add a spacer
            if(this.TextRenderOptions.Padding.HasValue && this.TextRenderOptions.Padding.Value.Left > Unit.Zero)
            {
                var spacer = new PDFTextRunSpacer(this.TextRenderOptions.Padding.Value.Left, 0, this.CurrentLine, this.TextComponent, null);
                this.CurrentLine.AddRun(spacer);
                //this.CurrentLineInset += spacer.Width;
                this.BeginningRun.LineInset += spacer.Width;
            }

            
            return true;
        }

        #endregion

        #region private PDFLayoutLine EnsureFirstLineAvailable()

        /// <summary>
        /// If there is no open line at the start, or after a hard return, then this created a new one (adding inset as required)
        /// </summary>
        /// <returns></returns>
        private PDFLayoutLine EnsureFirstLineAvailable(out bool startedLine)
        {
            startedLine = false;
            PDFLayoutPage pg = this.Context.DocumentLayout.CurrentPage;
            PDFLayoutBlock block = pg.LastOpenBlock();
            if (null == block || block.IsClosed)
            {
                this.Context.TraceLog.Add(TraceLevel.Error, LOG_CATEGORY, "There is no open block on page '" + pg.ToString() + "' to add content to.");
                return null;
                throw new InvalidOperationException("There is no open block to add the textual content to.");
            }
            PDFLayoutRegion reg = block.CurrentRegion;
            if (null == reg || reg.IsClosed)
            {
                this.Context.TraceLog.Add(TraceLevel.Error, LOG_CATEGORY, "There is no open region in block '" + block.ToString() + "' on page '" + pg.ToString() + "' to add content to.");
                return null;
                throw new InvalidOperationException("There is no open block to add the textual content to.");
            }
            PDFLayoutLine line;
            if (reg.HasOpenItem)
            {
                line = (PDFLayoutLine)reg.CurrentItem;
            }
            else
            {
                line = reg.BeginNewLine();
                startedLine = true;
                //No Inset spacer as this will be handled by the begin run
            }

            return line;
        }

        #endregion

        #region protected virtual PDFTextRunSpacer AddLineInsetRun(PDFUnit w, PDFUnit h, PDFLayoutLine line)

        /// <summary>
        /// Adds a spacer of the required width (and height) to the line - inheritors can override this value
        /// </summary>
        /// <param name="w"></param>
        /// <param name="h"></param>
        /// <param name="line"></param>
        protected virtual PDFTextRunSpacer AddLineInsetRun(Unit w, Unit h, PDFLayoutLine line, PDFTextRunNewLine newLine)
        {
            PDFTextRunSpacer spacer = new PDFTextRunSpacer(w, h, line, this.TextComponent, newLine);
            line.AddRun(spacer);
            return spacer;
        }

        #endregion

        #region protected virtual void AddHardReturn()

        /// <summary>
        /// We need to add an explict return
        /// </summary>
        protected virtual void AddHardReturn(Unit widthOfLastTextDraw)
        {
            AddReturn(widthOfLastTextDraw, true);
        }

        #endregion

        #region protected virtual void AddReturn(PDFUnit widthOfLastTextDraw, bool hardReturn)

        protected virtual void AddReturn(Unit widthOfLastTextDraw, bool hardReturn)
        {
            this.AssertCurrentLine();
            PDFLayoutLine line = this.CurrentLine;
            
            PDFTextRunNewLine br = new PDFTextRunNewLine(hardReturn, line, this.TextRenderOptions, this.TextComponent);


            
            line.AddRun(br);

            //The offset is from the start of the last text drawing operation 
            //and the offset of the start of the current line
            Unit lineright = widthOfLastTextDraw;
            
            Unit back = line.Width - lineright;


            if (line.Height == Unit.Zero && line.Runs.Count > 0) //Empty line
            {
                line.Runs.Insert(line.Runs.Count - 1, new PDFTextRunSpacer(0, this.TextRenderOptions.GetLineHeight(), line, this.TextComponent,
                    null));
            }

            if (this.TextRenderOptions.Leading.HasValue) //an explicit leading - always use.
                br.NewLineOffset = new Size(back, this.TextRenderOptions.Leading.Value);
            else
            {
                if (line.BaseLineOffset == 0) //we don't have any begins or ends affecting the flow
                    br.NewLineOffset = new Size(back, line.Height);
                else
                {
                    var h = line.GetLastTextHeight(this.TextRenderOptions.GetLineHeight());
                    br.NewLineOffset = new Size(back, h); // line.Height);
                }
            }

            

            PDFLayoutRegion reg = line.Region;
            reg.CloseCurrentItem();
            line = reg.BeginNewLine(this.TextRenderOptions.Leading.HasValue ? this.TextRenderOptions.Leading.Value.PointsValue : this.TextRenderOptions.Font.Size.PointsValue * 1.2);
            this.BeginningRun.Lines.Add(line);

            Unit inset;
            if (hardReturn)
            {
                inset = this.TextRenderOptions.GetFirstLineInset();
                if (inset < Unit.Zero) //a negative (hanging) indent is only for the first line, so the line after a return starts at the edge
                    inset = Unit.Zero;
            }
            else
                inset = Unit.Zero;

            PDFTextRunSpacer spacer = this.AddLineInsetRun(inset, 0, line, br);
            br.NextLineSpacer = spacer;
            this.CurrentLine = line;
            this.CurrentLineInset = inset;

        }

        

        #endregion

        #region protected virtual PDFUnit AddProxyCharacters(PDFTextProxyOp proxy)

        /// <summary>
        /// Add characters to the line(s), and returns the last width of the characters that were laid out.
        /// </summary>
        protected virtual Unit AddProxyCharacters(PDFTextProxyOp proxy)
        {
            this.AssertCurrentLine();

            
            Unit lineheight = this.TextRenderOptions.GetLineHeight();
            ZeroLineCounter zeros = new ZeroLineCounter();

            Size measured = Size.Empty;
            Size required = Size.Empty;

            PDFLayoutLine line = this.CurrentLine;
            PDFLayoutRegion reg = line.Region;

            Unit availH = reg.AvailableHeight;
            Unit availW = line.AvailableWidth;


            if (availH < lineheight)
            {
                if (this.Position.OverflowAction != OverflowAction.Clip)
                    availH = lineheight;
                else
                {
                    this.DoMoveToNextRegion(lineheight);

                    if (!this.ContinueLayout)
                        return Unit.Zero;
                }
            }

            //Measure the string an get the fitted characters

            int fitted;

            this.Context.PerformanceMonitor.Begin(PerformanceMonitorType.Text_Measure);
            char? appendChar;
            measured = this.MeasureString(availH, availW, proxy.Text, 0, out fitted, out appendChar);

            this.Context.PerformanceMonitor.End(PerformanceMonitorType.Text_Measure);

            required = new Size(measured.Width, lineheight);

            if (fitted < proxy.Text.Length) //cannot split a proxy - must simply be a single run.
            {
                //try on the next line to see if we can put everything on there.
                this.AddSoftReturn(0);

                if (!zeros.AssertIncrement(this.Context))
                    return Unit.Zero;

                availW = this.CurrentLine.AvailableWidth;

                this.Context.PerformanceMonitor.Begin(PerformanceMonitorType.Text_Measure);

                measured = this.MeasureString(availH, availW, proxy.Text, 0, out fitted, out appendChar);

                this.Context.PerformanceMonitor.End(PerformanceMonitorType.Text_Measure);

                if (fitted < proxy.Text.Length) //Still cannot fit the proxy so not much we can do. Log it and return
                {
                    this.Context.TraceLog.Add(TraceLevel.Warning, LOG_CATEGORY, "The text proxy  for '" + proxy.Text + "' could not fit the characters on a single line. Overflow of proxies is not currently supported.");
                    return measured.Width;
                }

                required = new Size(measured.Width, lineheight);
            }

            // everything fitted on the line
            
            zeros.Reset();
            this.AddProxyToCurrentLine(required, proxy);
            

            return required.Width;
        }

        #endregion

        public static char[] WhiteSpaceChars = new char[] { ' ', '\r', '\n', '\t', '\x00a0', '\x0085' };

        //Tracks if the previous character was whitespace across text operations, for capitalizing words.
        private bool _atWordStart = true;

        /// <summary>
        /// Applies the text-transform of the text options to the characters. 
        /// </summary>
        private string ApplyTextTransform(string chars)
        {
            if (string.IsNullOrEmpty(chars))
                return chars;

            switch (this.TextRenderOptions.TextTransform)
            {
                case Scryber.Text.TextTransform.Uppercase:
                    return chars.ToUpperInvariant();

                case Scryber.Text.TextTransform.Lowercase:
                    return chars.ToLowerInvariant();

                case Scryber.Text.TextTransform.Capitalize:
                    var builder = new System.Text.StringBuilder(chars.Length);
                    foreach (var c in chars)
                    {
                        if (char.IsWhiteSpace(c))
                        {
                            this._atWordStart = true;
                            builder.Append(c);
                        }
                        else if (this._atWordStart)
                        {
                            builder.Append(char.ToUpperInvariant(c));
                            this._atWordStart = false;
                        }
                        else
                            builder.Append(c);
                    }
                    return builder.ToString();

                default:
                    return chars;
            }
        }

        /// <summary>
        /// Checks the previous text on the current line, so a word continues across inline elements (e.g. for capitalize)
        /// </summary>
        private bool IsAtWordStartOnCurrentLine()
        {
            if (this.TextRenderOptions.TextTransform != Scryber.Text.TextTransform.Capitalize || null == this.CurrentLine)
                return true;

            for (var i = this.CurrentLine.Runs.Count - 1; i >= 0; i--)
            {
                if (this.CurrentLine.Runs[i] is PDFTextRunCharacter chars && !string.IsNullOrEmpty(chars.Characters))
                    return char.IsWhiteSpace(chars.Characters[chars.Characters.Length - 1]);
            }
            return true;
        }

        private string OptionallyRemoveWhiteSpaceInLayout(string chars)
        {
            if (this.CurrentLine != null)
            {
                if (this.CurrentLine.Runs.Count < 2) //no runs or just a begin text
                {
                    if (!string.IsNullOrEmpty(chars) && char.IsWhiteSpace(chars, 0))
                        chars = chars.TrimStart(WhiteSpaceChars);
                }
                else if (this.CurrentLine.Runs.Count == 2 && this.CurrentLine.Runs[0] is PDFLayoutInlineBegin && this.CurrentLine.Runs[1] is PDFTextRunBegin)
                {
                    if (!string.IsNullOrEmpty(chars) && char.IsWhiteSpace(chars, 0))
                        chars = chars.TrimStart(WhiteSpaceChars);
                }
            }

            return chars;
        }

        private bool EndsInASpace(PDFTextRunCharacter runChars)
        {
            if (string.IsNullOrEmpty(runChars.Characters))
                return false;
            char last = runChars.Characters[runChars.Characters.Length - 1];
            return last == ' ';
        }

        #region private void AddProxyToCurrentLine(PDFSize size, PDFTextProxyOp op)

        /// <summary>
        /// Creates a new Text character run and adds it to the current line.
        /// </summary>
        /// <param name="size">the size of the run in PDFUnits</param>
        /// <param name="chars">The characters that should be rendered in the run</param>
        private void AddProxyToCurrentLine(Size size, PDFTextProxyOp op)
        {
            this.AssertCurrentLine();
            PDFTextRunProxy run = new PDFTextRunProxy(size, op, this.CurrentLine, this.TextComponent);
            this.CurrentLine.AddRun(run);
        }

        #endregion

        #region text-overflow

        //The width used when measuring text that does not wrap (as in the graphics measuring)
        private const double UnboundedLineWidth = 500000;

        /// <summary>
        /// Returns true if the text does not wrap and needs to be cut to fit the line. That is if there is overflow text (e.g. an ellipsis)
        /// and the block hides its overflow (overflow: hidden or clip), or the block truncates its overflow (overflow: hidden),
        /// where the text is cut back to the last word that fits, as lines that overflow vertically are removed.
        /// </summary>
        private bool ShouldReplaceOverflowedText()
        {
            if (this.TextRenderOptions.WrapText != WordWrap.NoWrap)
                return false;

            var block = this.CurrentLine.Region.GetParentBlock();
            if (null == block)
                return false;

            var action = block.Position.OverflowAction;
            if (string.IsNullOrEmpty(this.TextRenderOptions.OverflowText))
                return action == OverflowAction.Truncate;
            else
                return action == OverflowAction.Clip || action == OverflowAction.Truncate;
        }

        /// <summary>
        /// If the characters are wider than the space available on the line, then they are shortened and the overflow text added instead.
        /// Returns false if they fit (or there is not a known width), so should be laid out as normal.
        /// </summary>
        private bool TryAddCharactersWithOverflowText(string chars, out Unit width)
        {
            width = Unit.Zero;

            PDFLayoutLine line = this.CurrentLine;
            Unit availW = line.AvailableWidth;
            Unit availH = line.Region.AvailableHeight;
            Unit lineheight = this.TextRenderOptions.GetLineHeight();

            if (availH < lineheight)
                availH = lineheight;

            //an unbounded line (e.g. an inline block without a width) cannot overflow
            if (availW.PointsValue <= 0 || availW.PointsValue >= UnboundedLineWidth / 2)
                return false;

            var measured = this.MeasureString(availH, availW, chars, 0, out int allFitted, out char? appendChar);
            if (measured.Width <= availW)
                return false;

            var overflow = this.TextRenderOptions.OverflowText;

            if (string.IsNullOrEmpty(overflow))
                return this.AddCharactersToLastFittingWord(chars, availW, availH, lineheight, out width);

            var overflowWidth = this.MeasureString(availH, new Unit(UnboundedLineWidth, PageUnits.Points), overflow, 0, out int overflowFitted, out char? overflowAppend).Width;

            string final;
            if (overflowWidth > availW)
            {
                //not even the overflow text will fit
                return true; //nothing is added
            }

            //measure how many characters fit in the space less the overflow text, allowing a split at any character
            var options = this.TextRenderOptions.Clone();
            options.WrapText = WordWrap.Character;
            options.HyphenationStrategy = new PDFHyphenationStrategy(null, null, 1, 1, 1);

            var target = availW - overflowWidth;
            int fitted = 0;
            if (target > Unit.Zero)
                this.Context.Graphics.MeasureString(chars, 0, new Size(target, availH), options, out fitted, out char? ignored);

            final = fitted > 0 ? chars.Substring(0, fitted).TrimEnd() + overflow : overflow;

            var finalWidth = this.MeasureString(availH, new Unit(UnboundedLineWidth, PageUnits.Points), final, 0, out int finalFitted, out char? finalAppend).Width;
            this.AddCharactersToCurrentLine(new Size(finalWidth, lineheight), final);
            width = finalWidth;
            return true;
        }

        /// <summary>
        /// Adds the characters up to the last word that fits on the line, dropping the rest (as for overflow: hidden).
        /// If the first word is wider than the line, it is cut at the last character that fits, as a wrapping line would be.
        /// </summary>
        private bool AddCharactersToLastFittingWord(string chars, Unit availW, Unit availH, Unit lineheight, out Unit width)
        {
            var options = this.TextRenderOptions.Clone();
            options.WrapText = WordWrap.Word;
            options.HyphenationStrategy = null;

            int fitted = 0;
            this.Context.Graphics.MeasureString(chars, 0, new Size(availW, availH), options, out fitted, out char? ignored);

            var final = fitted > 0 ? chars.Substring(0, fitted).TrimEnd() : string.Empty;
            width = Unit.Zero;

            if (final.Length > 0)
            {
                var finalWidth = this.MeasureString(availH, new Unit(UnboundedLineWidth, PageUnits.Points), final, 0, out int finalFitted, out char? finalAppend).Width;
                this.AddCharactersToCurrentLine(new Size(finalWidth, lineheight), final);
                width = finalWidth;
            }
            return true;
        }

        #endregion

        #region protected virtual PDFUnit AddCharacters(string chars)

        /// <summary>
        /// Add characters to the line(s), and returns the last width of the characters that were laid out.
        /// </summary>
        protected virtual Unit AddCharacters(string chars)
        {
            this.AssertCurrentLine();

            //Text that does not wrap, in a block that clips, can have the end replaced with an ellipsis (text-overflow)
            if (this.ShouldReplaceOverflowedText() && this.TryAddCharactersWithOverflowText(chars, out Unit overflowWidth))
                return overflowWidth;

            Unit lineheight = this.TextRenderOptions.GetLineHeight();
            int offset = 0;
            ZeroLineCounter zeros = new ZeroLineCounter();
            
            Size measured = Size.Empty;
            Size required = Size.Empty;

            while (offset < chars.Length)
            {
                //Check that we have enough space for the next line

                PDFLayoutLine line = this.CurrentLine;
                PDFLayoutRegion reg = line.Region;
                Unit availH = reg.AvailableHeight;
                Unit availW = line.AvailableWidth;

                if (availH < lineheight)
                {
                    if (this.IsInClippedRegion() == false) //.Position.OverflowAction != OverflowAction.Clip)
                    {
                        this.DoMoveToNextRegion(lineheight);

                        if (!this.ContinueLayout)
                            return Unit.Zero;
                        else
                        {
                            line = this.CurrentLine;
                            reg = line.Region;
                            availW = line.AvailableWidth;
                            availH = reg.AvailableHeight;

                            if (availH < Unit.Zero)
                                availH = lineheight;
                        }
                    }
                    else
                    {
                        //Carry on in the clipped region, but say that the rest of the text will not all be visible
                        var clip = this.GetClippingBlock();
                        if (null != clip && clip.Position.OverflowAction == OverflowAction.Clip)
                            LayoutEngineBase.LogLostContent(this.Context, this.TextComponent, clip, "is clipped by " + LayoutEngineBase.DescribeComponent(clip.Owner) + ", because it does not fit in the available height and its overflow is clipped, so not all of it will be visible");
                        availH = lineheight;
                    }
                    
                }

                //Measure the string an get the fitted characters
                
                Context.PerformanceMonitor.Begin(PerformanceMonitorType.Text_Measure);

                int fitted;
                char? appendChar;
                measured =this.MeasureString(availH, availW, chars, offset, out fitted, out appendChar);

                Context.PerformanceMonitor.End(PerformanceMonitorType.Text_Measure);

                required = new Size(measured.Width, lineheight);

                if (fitted <= 0) //nothing fitted on the line
                {
                    this.AddSoftReturn(0);
                    if (!zeros.AssertIncrement(this.Context))
                        return Unit.Zero;

                    //a space that did not fit at the end of the line is not carried to the start of the new line (as the space of a word that wraps)
                    while (offset < chars.Length && char.IsWhiteSpace(chars, offset))
                        offset++;
                }
                else if (fitted + offset == chars.Length) // everything fitted on the line
                {
                    zeros.Reset();
                    string all = offset == 0 ? chars : chars.Substring(offset);

                    if (appendChar.HasValue)
                        all += appendChar.Value;

                    //if (offset == 0)
                        this.AddCharactersToCurrentLine(required, all);
                    //else
                    //    this.AddCharactersToCurrentLine(required, chars, offset, fitted);
                    offset += fitted;
                }
                else if (IsBrokenInWord(chars, offset, fitted) && CanSplitOnWordsOnly() && !IsEmptyLine()) //don't break on words unless we have to.
                {
                    this.AddSoftReturn(0);
                    if (!zeros.AssertIncrement(this.Context))
                        return Unit.Zero;
                    
                    if(char.IsWhiteSpace(chars, 0))
                        chars = chars.TrimStart();
                }
                else if (ShouldKeepWordWhole(chars, offset, fitted, appendChar)) //a word longer than the line overflows it
                {
                    zeros.Reset();

                    int end = offset + fitted;
                    while (end < chars.Length && !char.IsWhiteSpace(chars, end))
                        end++;

                    string word = chars.Substring(offset, end - offset);
                    measured = this.MeasureString(availH, new Unit(UnboundedLineWidth, PageUnits.Points), word, 0, out int wordFitted, out char? wordAppend);
                    required = new Size(measured.Width, lineheight);

                    this.AddCharactersToCurrentLine(required, word);
                    offset = end;

                    while (offset < chars.Length && char.IsWhiteSpace(chars, offset))
                        offset++;

                    if (offset < chars.Length)
                        this.AddSoftReturn(measured.Width);
                }
                else //partial fit
                {
                    zeros.Reset();

                    string partial = chars.Substring(offset, fitted);
                    if (appendChar.HasValue)
                        partial += appendChar.Value;

                    this.AddCharactersToCurrentLine(required, partial);
                    //this.AddCharactersToCurrentLine(required, chars, offset, fitted);
                    
                    offset += fitted;

                    //Consume any white space as we are now on a new line.
                    //We should never get here for NoWrap as it will alywys fit all characters one one line.
                    while (offset < chars.Length && char.IsWhiteSpace(chars, offset))
                        offset++;

                    if (offset < chars.Length)
                        this.AddSoftReturn(measured.Width);

                }
            }
            return required.Width;
        }

        #endregion

        /// <summary>
        /// Returns true if we are laying out text in the last column of block that is clipped. This means we just continue with the layout
        /// </summary>
        /// <returns></returns>
        protected virtual bool IsInClippedRegion()
        {
            if (_cachedIsInClipped.HasValue)
                return _cachedIsInClipped.Value;
            
            var isInClipped = false;
            
            var block = this.CurrentLine.Region.GetParentBlock();
            while (null != block)
            {
                if ((block.Position.OverflowAction == OverflowAction.Clip || block.Position.OverflowAction == OverflowAction.Visible)
                    && block.CurrentRegion == block.Columns[block.Columns.Length - 1])
                {
                    isInClipped = true;
                    _cachedClippingBlock = block;
                    break;
                }

                block = block.GetParentBlock();
            }

            _cachedIsInClipped = isInClipped;
            return isInClipped;
        }

        /// <summary>
        /// The block that stops this text overflowing (found by IsInClippedRegion), or null.
        /// </summary>
        protected PDFLayoutBlock GetClippingBlock()
        {
            return this.IsInClippedRegion() ? _cachedClippingBlock : null;
        }

        private PDFLayoutBlock _cachedClippingBlock;

        private bool? _cachedIsPositioned;
        private bool? _cachedIsInClipped;

        /// <summary>
        /// Returns true if we are laying out text in the last column of an absolute or relatively positioned block. This means we do not overflow
        /// </summary>
        /// <returns></returns>
        protected virtual bool IsInAbsoluteOrRelativeRegion()
        {
            if (_cachedIsPositioned.HasValue)
                return _cachedIsPositioned.Value;
            
            var ispositioned = false;
            
            var block = this.CurrentLine.Region.GetParentBlock();
            while (null != block)
            {
                if ((block.Position.PositionMode == PositionMode.Absolute || block.Position.PositionMode == PositionMode.Fixed))
                    //&& block.CurrentRegion == block.Columns[block.Columns.Length - 1])
                {
                    ispositioned = true;
                    break;
                }
                else if (block.Position.DisplayMode == DisplayMode.InlineBlock)
                {
                    ispositioned = true;
                    break;
                }

                block = block.GetParentBlock();
            }

            _cachedIsPositioned = ispositioned;
            return ispositioned;
        }

        #region private bool CanSplitOnWordsOnly()

        /// <summary>
        /// If the current text render options allows splitting on characters returns false.
        /// For all other scenarios, we should not be splitting text inside words, only on white space boundaries.
        /// </summary>
        /// <returns></returns>
        private bool CanSplitOnWordsOnly()
        {
            bool wordsOnly;
            if (this.TextRenderOptions.WrapText.HasValue)
                wordsOnly = (this.TextRenderOptions.WrapText.Value != WordWrap.Character);
            else
                wordsOnly = true;

            return wordsOnly;
        }

        #endregion

        /// <summary>
        /// Returns true if the fitted characters would break the first word on an empty line, and the word should
        /// instead be kept whole and overflow the line - as overflow-wrap is normal and the text does not break on characters or hyphenate.
        /// </summary>
        private bool ShouldKeepWordWhole(string chars, int start, int count, char? appendChar)
        {
            if (appendChar.HasValue || count <= 0 || start + count >= chars.Length)
                return false;

            var wrap = this.TextRenderOptions.OverflowWrap;
            if (wrap.HasValue && wrap.Value != OverflowWrap.Normal)
                return false;

            if (!CanSplitOnWordsOnly())
                return false;

            if (char.IsWhiteSpace(chars, start + count) || char.IsWhiteSpace(chars, start + count - 1) || chars[start + count - 1] == '-')
                return false;

            return IsEmptyLine();
        }

        #region private bool IsBrokenInWord(string chars, int start, int count)

        /// <summary>
        /// Checks to see if the fitted string is a split inside a word, rather than at a word boundary (or hyphen).
        /// </summary>
        /// <param name="chars"></param>
        /// <param name="start"></param>
        /// <param name="count"></param>
        /// <returns></returns>
        private bool IsBrokenInWord(string chars, int start, int count)
        {
            if (char.IsWhiteSpace(chars, start + count))
                return false;
            else if (char.IsWhiteSpace(chars, start + count - 1))
                return false;
            else if (chars[start + count - 1] == '-') //broken just after a hyphen is allowed
                return false;
            else if (this.CurrentLine.HasInlineContent)
                return true;
            else
                return false;
                
        }

        #endregion

        #region private bool IsEmptyLine()

        /// <summary>
        /// Retruns true if the current line has no entries or non-character runs
        /// </summary>
        /// <returns></returns>
        private bool IsEmptyLine()
        {
            if (this.CurrentLine.HasInlineContent == false)
                return true;
            else
            {
                for (int i = 0; i < this.CurrentLine.Runs.Count; i++)
                {
                    PDFLayoutRun run = this.CurrentLine.Runs[i];
                    if (run is PDFTextRunBegin)
                        continue;
                    else if (run is PDFTextRunSpacer)
                        continue;
                    else if (run is PDFLayoutPositionedRegionRun)
                        continue;
                    else if (run is PDFLayoutInlineBegin)
                        continue;
                    else
                        return false;
                }
                return true;
            }
        }

        #endregion

        #region private PDFSize MeasureString(string chars, int offset, out int fitted)

        /// <summary>
        /// Measures all the characters on a specified string returning their size 
        /// 6based on how many fitted in the available space.
        /// </summary>
        /// <param name="chars"></param>
        /// <param name="offset"></param>
        /// <param name="fitted"></param>
        /// <param name="availh">The available height in the current region</param>
        /// <returns></returns>
        private Size MeasureString(Unit availh, Unit availw, string chars, int offset, out int fitted, out char? appendChar)
        {
            Size available = new Size(availw, availh);
            PDFTextRenderOptions opts = this.TextRenderOptions;
            
            Size measured;
            
            measured = this.Context.Graphics.MeasureString(chars, offset, available, opts, out fitted, out appendChar);
            return measured;
        }

        #endregion

        #region private void AddCharactersToCurrentLine(PDFSize size, string chars)

        /// <summary>
        /// Creates a new Text character run and adds it to the current line.
        /// </summary>
        /// <param name="size">the size of the run in PDFUnits</param>
        /// <param name="chars">The characters that should be rendered in the run</param>
        private void AddCharactersToCurrentLine(Size size, string chars)
        {
            this.AssertCurrentLine();

            PDFTextRunCharacter run = new PDFTextRunCharacter(size, chars, this.CurrentLine, this.TextComponent);
            this.CurrentLine.AddRun(run);
        }

        #endregion

        #region private void AddCharactersToCurrentLine(PDFSize size, string chars)

        /// <summary>
        /// Creates a new Text character run and adds it to the current line.
        /// </summary>
        /// <param name="size">the size of the run in PDFUnits</param>
        /// <param name="chars">The characters that should be rendered in the run</param>
        private void AddCharactersToCurrentLine(Size size, string chars, int startOffset, int count)
        {
            this.AssertCurrentLine();

            PDFTextRunPartialCharacter run = new PDFTextRunPartialCharacter(size, chars, startOffset, count, this.CurrentLine, this.TextComponent);
            this.CurrentLine.AddRun(run);
        }

        #endregion

        #region private void AddSoftReturn(PDFUnit widthOfLastTextDraw)

        /// <summary>
        /// Closes the current line and begins a new one
        /// </summary>
        private void AddSoftReturn(Unit widthOfLastTextDraw)
        {
            AddReturn(widthOfLastTextDraw, false);
        }

        #endregion

        #region protected virtual void EndText()

        /// <summary>
        /// Close down and end the text
        /// </summary>
        protected virtual void EndText()
        {
            if (this.ContinueLayout)
            {
                this.AssertCurrentLine();

                if ((this.TextRenderOptions.InlinePadding.HasValue &&
                     this.TextRenderOptions.InlinePadding.Value.Right > Unit.Zero))
                {
                    var spacer = new PDFTextRunSpacer(this.TextRenderOptions.InlinePadding.Value.Right, 0,
                            this.CurrentLine, this.TextComponent, null);
                    this.CurrentLine.AddRun(spacer);
                    
                    //this.CurrentLineInset += spacer.Width;
                    //this.BeginningRun.LineInset += spacer.Width;
                }
                
                if (this.TextRenderOptions.Padding.HasValue && this.TextRenderOptions.Padding.Value.Right > Unit.Zero)
                {
                    var spacer = new PDFTextRunSpacer(this.TextRenderOptions.Padding.Value.Right, 0, this.CurrentLine, this.TextComponent, null);
                    this.CurrentLine.AddRun(spacer);
                    //this.CurrentLineInset += spacer.Width;
                    //this.BeginningRun.LineInset += spacer.Width;
                }
                
               

                PDFTextRunEnd end = new PDFTextRunEnd(this.BeginningRun, this.CurrentLine, this.TextComponent);
                this.CurrentLine.AddRun(end);
            }
        }

        #endregion

        #region private void AssertCurrentLine()

        /// <summary>
        /// Checks to make sure that there is a CurrentLine, and that it is open.
        /// </summary>
        private void AssertCurrentLine()
        {
            if (null == this.CurrentLine)
                throw new ArgumentNullException("CurrentLine");
            if (this.CurrentLine.IsClosed)
                throw new InvalidOperationException("CurrentLine");
        }

        #endregion



        //
        // overflow operations
        //


        protected virtual void DoMoveToNextRegion(Unit lineheight)
        {
            PDFLayoutLine lastline = this.CurrentLine;

            

            bool newPage;
            PDFLayoutRegion origRegion = lastline.Region;
            PDFLayoutBlock origBlock = (PDFLayoutBlock)origRegion.Parent;
            PDFLayoutRegion region = origRegion;
            PDFLayoutBlock block = origBlock;
            LayoutEngineBase engine = this.ParentEngine as LayoutEngineBase;
            if (null == engine)
                throw new NullReferenceException("Parent engine was not the expected BlockLayoutEngine. A Hack that is needed for overflowing textual content");

            else if (IsInAbsoluteOrRelativeRegion())
            {
                //if (this.Context.TraceLog.ShouldLog(TraceLevel.Message))
                //    this.Context.TraceLog.Add(TraceLevel.Message, LOG_CATEGORY, "Cannot layout any more text for component '" + this.TextComponent.ID + "'. Available space full inside a relative or absolute region - they do not overflow.");

                this.ContinueLayout = true;
                return;
            }
            
            this.EndText(); //Always end this block of text
            
            if (engine.MoveToNextRegion(lineheight, ref region, ref block, out newPage))
            {
                
                
                if (!this.StartText())
                    return;
            }
            else
            {
                if (this.Context.TraceLog.ShouldLog(TraceLevel.Message))
                    this.Context.TraceLog.Add(TraceLevel.Message, LOG_CATEGORY, "Cannot layout any more text for component '" + this.TextComponent.ID + "'. Available space full and cannot move to another region.");

                LayoutEngineBase.LogLostContent(this.Context, this.TextComponent, block ?? this.CurrentLine?.Region?.GetParentBlock(), "does not fit in the space available and cannot move onto another page or column, so the rest of it is not laid out");

                if (null != region && IsEmptyText(region))
                {
                    if (region.Parent == block && block.Columns.Length == 1)
                        block.ExcludeFromOutput = true;

                    region.ExcludeFromOutput = true;
                }

                this.ContinueLayout = false;
            }
        }

        private bool IsEmptyBlock(PDFLayoutBlock block)
        {
            if (block.Columns.Length == 1 &&
                block.Position.Width.HasValue == false &&
                block.Position.Height.HasValue == false &&
                block.Position.MinimumHeight.HasValue == false &&
                block.Position.MinimumWidth.HasValue == false)

                return true;

            else
                return false;
        }

        protected bool IsEmptyText(PDFLayoutRegion region)
        {
            var currblock = this.Context.DocumentLayout.CurrentPage.CurrentBlock.LastOpenBlock();

            if (currblock.Position.PositionMode == PositionMode.Absolute || currblock.Position.PositionMode == PositionMode.Fixed)
                return false;

            if (null != currblock && null != currblock.CurrentRegion && region == currblock.CurrentRegion)
                return false;

            
            if (region.Contents.Count > 1)
                return false;
            var line = region.Contents[0] as PDFLayoutLine;

            if (null == line) //It's a block not a line
                return false;

            else if (line.HasInlineContent == false) //empty so true
                return true;

            if (line.Runs.Count != 2)
                return false;

            //We have a start and end run without any characters.
            if (line.Runs[0] is PDFTextRunBegin && line.Runs[1] is PDFTextRunEnd)
                return true;

            return false;
        }

        public bool MoveToNextPage(IComponent initiator, Style initiatorStyle, Stack<PDFLayoutBlock> depth, ref PDFLayoutRegion region, ref PDFLayoutBlock block)
        {
            throw new NotSupportedException("TextLayoutEngine should never be the top layout engine - and therefore should never control pages");
        }

        public PDFLayoutBlock CloseCurrentBlockAndStartNewInRegion(PDFLayoutBlock blockToClose, PDFLayoutRegion joinToRegion)
        {
            throw new NotSupportedException("CloseCurrentBlockAndStartNewInRegion should never be called on the text layout engine.");
        }

        #region IDisposable Implementation

        protected virtual void Dispose(bool disposing)
        {
        }

        /// <summary>
        /// Releases any unmanaged resources in this instance
        /// </summary>
        public void Dispose()
        {
            this.Dispose(true);
        }

        #endregion

        //
        // innerclasses
        //

        #region private class ZeroLineCounter

        /// <summary>
        /// Counts the number of lines that are zero length and if over a predefined threshold 
        /// will throw an exception to break out of the loop.
        /// </summary>
        private class ZeroLineCounter
        {
            private const int ZeroCharactersPerThreshold = 2;

            private int _count = 0;

            public bool LastWasZero
            {
                get { return _count > 0; }
            }

            public bool AssertIncrement(PDFLayoutContext context)
            {
                this._count++;

                if (this._count > ZeroCharactersPerThreshold)
                {

                    context.TraceLog.Add(TraceLevel.Error, "Text Layout", "Fell into a suspected never ending loop of laying out zero characters per line. Breaking out ungracefully");
                    return false;

                }
                else
                    return true;
            }

            public void Reset()
            {
                _count = 0;
            }
        }

        #endregion
    }
}
