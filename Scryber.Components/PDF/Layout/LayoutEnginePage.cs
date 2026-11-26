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
using System.Text;
using Scryber.Styles;
using Scryber.Drawing;
using Scryber.Components;
using Scryber.PDF.Graphics;

namespace Scryber.PDF.Layout
{
    public class LayoutEnginePage : LayoutEngineBase
    {

        private StyleStack _origStyleStack;

        /// <summary>
        /// True while laying out the content of a generated page header or footer.
        /// Header/footer content is regenerated on every page, so a page-break request
        /// originating from within it (e.g. break-after/break-before: always|page) must
        /// not be allowed to build another page - that would regenerate the same header
        /// or footer, hit the same break request, and recurse without end.
        /// </summary>
        private bool _isLayingOutHeaderOrFooter;

        //
        // properties
        //

        #region protected PDFStyleStack PageStyleStack {get;set;}

        /// <summary>
        /// Gets or sets the style stack for the page
        /// (so continuation headers and footers can use this when content is overflowed, rather than the full stack).
        /// </summary>
        protected StyleStack PageStyleStack
        {
            get { return _origStyleStack; }
            set { _origStyleStack = value; }
        }

        #endregion

        #region protected PDFPage Page {get;}

        /// <summary>
        /// Gets the page definition associated with this engine
        /// </summary>
        protected PageBase Page
        {
            get { return this.Component as PageBase; }
        }

        #endregion

        //
        // ctor(s)
        //

        #region public PageLayoutEngine(PDFPageBase pg, IPDFLayoutEngine parent)

        /// <summary>
        /// Creates a new instance of the page layout engine that laysout the content of the page.
        /// </summary>
        /// <param name="pg">The page definition that contains all the components to layout</param>
        /// <param name="context">The layout context</param>
        /// <param name="style">The full style associated with the page </param>
        public LayoutEnginePage(PageBase pg, IPDFLayoutEngine parent)
            : base(pg, parent)
        {
        }

        #endregion


        //
        // overrides
        //


        /// <summary>
        /// Main overridden method
        /// </summary>
        protected override void DoLayoutComponent()
        {
            if(!this.ShouldLayoutComponent(this.Component, this.FullStyle))
                return;
            
            IDisposable record = this.Context.PerformanceMonitor.Record(PerformanceMonitorType.Layout_Pages, "Page " + this.Component.ID);

            //Take a copy of the style stack for the header and footer
            this.PageStyleStack = this.Context.StyleStack.Clone();

            // Build an effective style that merges @page pseudo-class overrides for this page index
            // without permanently mutating this.FullStyle (which is reused for continuation pages).
            var firstPageIndex = this.DocumentLayout.AllPages.Count;
            var effectiveStyle = this.GetEffectiveStyleForPage(firstPageIndex);

            //Get the page size and position options
            PageSize pgsize = effectiveStyle.CreatePageSize();
            pgsize = this.GetNextPageSize(this.Component, effectiveStyle, pgsize, false);

            var isInPositioned = this.Context.PositionDepth > 0;
            PDFPositionOptions options = effectiveStyle.CreatePostionOptions(isInPositioned);


            // When effectiveStyle == FullStyle, no @page pseudo-class rules matched, so
            // options.Margins has no page margins. Fall back to CurrentPageSize margins (pgsize.Margins)
            // which were populated from GetPageStyle("", -1) during document layout creation.
            // When effectiveStyle != FullStyle, options.Margins was already populated by
            // effectiveStyle.CreatePostionOptions() with the correct merged (base + pseudo-class) margins.
            if (ReferenceEquals(effectiveStyle, this.FullStyle) && pgsize.Margins != null)
            {
                var updated = options.Margins;
                if(pgsize.Margins.Left.HasValue)
                    updated.Left = pgsize.Margins.Left.Value;
                if(pgsize.Margins.Top.HasValue)
                    updated.Top = pgsize.Margins.Top.Value;
                if(pgsize.Margins.Right.HasValue)
                    updated.Right = pgsize.Margins.Right.Value;
                if(pgsize.Margins.Bottom.HasValue)
                    updated.Bottom = pgsize.Margins.Bottom.Value;

                options.Margins = updated;
            }
            
            


            //Size, border, margins
            Rect bounds = new Rect(Point.Empty, pgsize.Size);
            Rect contentrect = GetContentRectFromBounds(bounds, options.Margins, options.Padding);


            //Columns
            PDFColumnOptions colOpts = this.FullStyle.CreateColumnOptions();

            //Overflow
            OverflowAction action = options.OverflowAction;
            
            

            PDFLayoutPage pg = BuildNewPage(pgsize, options, colOpts, action);

            //Graphics
            PDFGraphics g = pg.CreateGraphics(null, this.StyleStack, this.Context);

            this.Context.Graphics = g;

            //Register page numbering
            PageNumberOptions numbers = this.GetPageNumbering(this.FullStyle);
            this.RegisterPageNumbering(pg, numbers);

            this.LayoutPageContent();
            


            //close the last page
            PDFLayoutPage last = this.DocumentLayout.CurrentPage;
            if(last.IsClosed == false)
                last.Close();

            //Unregister the page numbers.
            this.UnRegisterPageNumbering(last, numbers);
            
            //release graphics
            this.Context.Graphics = null;

            g.Dispose();
            record.Dispose();

        }

        // Tracks the most recently encountered named @page group, updated when content sections
        // with a page: CSS property are encountered. Used so that BuildContinuationPage and
        // GetEffectiveStyleForPage can apply pseudo-class styles for named @page rules.
        private string _currentPageName = string.Empty;

        private PageNumberGroup _numbergroup;
        private int _firstpageIndex;

        protected virtual void RegisterPageNumbering(PDFLayoutPage page, PageNumberOptions options)
        {
            this._numbergroup = this.DocumentLayout.RegisterPageNumbering(page, options);
            _firstpageIndex = page.PageIndex;

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, LayoutEnginePage.LOG_CATEGORY, "Registered the page numbering");
        }

        protected virtual void UnRegisterPageNumbering(PDFLayoutPage last, PageNumberOptions options)
        {
            this.DocumentLayout.UnRegisterPageNumbering(last, _numbergroup);

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, LayoutEnginePage.LOG_CATEGORY, "Un-registered the page numbering");
        }

        private PageSize GetNextPageSize(IComponent owner, Style full, PageSize orig, bool isContinuation)
        {
            var curr = this.DocumentLayout.CurrentPageSize.Clone();
            
            if(null == curr)
                throw new InvalidOperationException("Cannot get the current page size from the document layout, this should always be set when we are laying out a page");
                
            Size size;
            
            StyleValue<PaperSize> paper;
            StyleValue<PaperOrientation> orient;
            PaperOrientation orientVal= PaperOrientation.Portrait;

            if(full.TryGetValue(StyleKeys.PagePaperSizeKey, out paper))
            {
                //we have an explicit size defined on the page, so use this, and check for orientation as well (default is portrait).

                if(paper.Value(full) == PaperSize.Custom)
                {
                    //If we have a custom paper size, then we need to get the size from the page size group key.
                    var pgSize = full.CreatePageSize();
                    size = pgSize.Size;


                    if(full.TryGetValue(StyleKeys.PageWidthKey, out var width))
                    {
                        size.Width = width.Value(full);
                    }
                    
                    if(full.TryGetValue(StyleKeys.PageHeightKey, out var height))
                    {
                        size.Height = height.Value(full);
                    }
            
                }
                else
                {
                    //check for orientation as well (default is portrait).
                    if(full.TryGetValue(StyleKeys.PageOrientationKey, out orient))
                    {
                        orientVal = orient.Value(full);
                    }

                    
                    size = Papers.GetSizeInMM(paper.Value(full));

                    if(orientVal == PaperOrientation.Landscape)
                    {
                        size = new Size(size.Height, size.Width);
                    }
                }
                curr.Size = size;
                return curr;

            }
            else if(full.IsValueDefined(StyleKeys.PageWidthKey) || full.IsValueDefined(StyleKeys.PageHeightKey))
            {
                var pgSize = full.CreatePageSize();
                size = pgSize.Size;

                if(full.TryGetValue(StyleKeys.PageWidthKey, out var width))
                {
                    size.Width = width.Value(full);
                }
                
                if(full.TryGetValue(StyleKeys.PageHeightKey, out var height))
                {
                    size.Height = height.Value(full);
                }
                curr.Size = size;
                return curr;
            }
            else if(full.TryGetValue(StyleKeys.PageOrientationKey, out orient))
            {
                //If we have an orientation but no paper size, then we need to use the current paper size for the page.
                size = curr.Size;
                if(orient.Value(full) == PaperOrientation.Landscape && size.Width < size.Height)
                {
                    size = new Size(size.Height, size.Width);
                }
                curr.Size = size;
            }
            else
            {
                //No explicit page size or orientation,
                // so just return the current page size if we are a continuation and we have no explicit page group
                if (isContinuation  && !full.IsValueDefined(StyleKeys.PageNameGroupKey))
                    return orig;
                else //we are not a continuation, or we do have an explicit size which will be picked up from the style page: [group name]
                    return curr;
            }


            //old code to get the page size from the page name group key, but we are now pushing page sizes onto the stack, so this is no longer needed, but we will keep it here for reference for now.    
            var name = full.GetValue(StyleKeys.PageNameGroupKey, string.Empty);

            if(!string.IsNullOrEmpty(name))
            {
                var style = new Style();
                var prev = this.Page.StyleClass;

                if (name != "initial") //The use of initial will make this the default sizes, otherwise we look for the page selector with the class name selector.
                    this.Page.StyleClass = name;

                style = this.DocumentLayout.DocumentComponent.GetAppliedStyle(this.Page, style);

                var pgSize = style.CreatePageSize();
                orig = pgSize;

                this.Page.StyleClass = prev;
            }

            return orig;
        }

        /// <summary>
        /// Checks the overflow style and if new pages are supported closes the current page layout and
        /// creates a new page layout (becomming the current page) and returns true. 
        /// If overflow is not supported - returns false
        /// </summary>
        /// <param name="region">If there is a change in current page, this is set to the new region</param>
        /// <param name="block">If there is a change in current page, this is set to the new block</param>
        /// <returns></returns>
        public override bool MoveToNextPage(IComponent initiator, Style initiatorStyle, Stack<PDFLayoutBlock> depth, ref PDFLayoutRegion region, ref PDFLayoutBlock block)
        {
            if (_isLayingOutHeaderOrFooter)
            {
                //Header/footer content is regenerated on every page it appears on, so honouring a
                //page-break request from within it would regenerate the same header/footer, hit the
                //same break request, and build new pages without end. Treat this as unable to overflow.
                if (this.Context.ShouldLogVerbose)
                    this.Context.TraceLog.Add(TraceLevel.Verbose, LOG_CATEGORY, "Ignoring a page break requested from within page header/footer content for " + this.Component);

                return false;
            }

            if (this.DocumentLayout.IsReEntered)
            {
                //An earlier page has been re-entered (PDFLayoutDocument.ReEnter). A new page here would be added
                //after the last page, not after the re-entered one, so the content would land out of order.
                //The code that re-entered decides where overflow goes; if it reaches here, it cannot overflow.
                if (this.Context.ShouldLogVerbose)
                    this.Context.TraceLog.Add(TraceLevel.Verbose, LOG_CATEGORY, "Cannot start a new page for " + this.Component + " while " + this.DocumentLayout.CurrentReEntry + " is open");

                return false;
            }

            StyleValue<OverflowAction> action;
            if (this.FullStyle.TryGetValue(StyleKeys.OverflowActionKey, out action) && action.Value(this.FullStyle) == OverflowAction.NewPage)
            {
                PDFLayoutPage lastpage = this.DocumentLayout.CurrentPage;
                PDFLayoutBlock open = lastpage.ContentBlock;
                if (open.IsClosed)
                    open = null;
                else
                    open = open.LastOpenBlock();

                List<PDFLayoutBlock> toclose = new List<PDFLayoutBlock>(depth);

                for (int i = toclose.Count - 1; i >= 0; i--)
                {
                    open = toclose[i];
                    if (open.CurrentRegion != null && open.CurrentRegion.IsClosed == false)
                    {
                        PDFLayoutRegion openRegion = open.CurrentRegion;
                        openRegion.Close();
                    }

                    PDFLayoutBlock parent = open.Parent as PDFLayoutBlock;
                    if (null != parent)
                    {
                        PDFLayoutRegion parentRegion = parent.CurrentRegion;
                        if (null != parentRegion)
                        {
                            open.Close();
                            parentRegion.AddToSize(open);
                        }
                    }

                    //open = parent;
                }
                lastpage.Close();
                var pgSize = this.GetNextPageSize(initiator, initiatorStyle, lastpage.Size, true);
                PDFLayoutPage page = BuildContinuationPage(lastpage, pgSize);

                block = page.CurrentBlock;
                region = block.CurrentRegion;

                depth.Pop(); //As we build the PageBlock, and the inner ContentBlock we need to pop again.
                if(this.Context.ShouldLogVerbose)
                    this.Context.TraceLog.Add(TraceLevel.Verbose, LOG_CATEGORY, "Built a new continuation page for " + this.Component + " and recreated the " + toclose.Count + " blocks and regions on the new page");
                return true;
            }
            else
            {
                if (this.Context.ShouldLogVerbose)
                    this.Context.TraceLog.Add(TraceLevel.Verbose, LOG_CATEGORY, "Cannot overflow content for page " + this.Component + " halting the continued layout by returning false");
                
                return false; //Cannot overflow
            }
        }

        #region protected virtual PDFLayoutPage BuildContinuationPage(PDFLayoutPage copyfrom)

        /// <summary>
        /// Based on the sizeing and style of the last page buids a continuation page that content can flow into
        /// </summary>
        /// <param name="copyfrom"></param>
        /// <returns></returns>
        protected virtual PDFLayoutPage BuildContinuationPage(PDFLayoutPage copyfrom, PageSize size)
        {
            //Take a reference of the current stack and replace with the page stack from first page
            StyleStack orig = this.Context.StyleStack;
            this.Context.StyleStack = this.PageStyleStack;

            // Compute effective style for this continuation page index, applying @page pseudo-class
            // overrides (:first, :left, :right) without mutating this.FullStyle.
            var continuationIndex = this.DocumentLayout.AllPages.Count;
            var effectiveStyle = GetEffectiveStyleForPage(continuationIndex);

            // Recompute the page size from the effective style so that :first size override
            // does not bleed into continuation pages.
            PageSize continuationSize = GetNextPageSize(this.Component, effectiveStyle, size, true);
            PDFPositionOptions continuationOptions = effectiveStyle.CreatePostionOptions(false);

            PDFLayoutPage page = this.BuildNewPage(continuationSize, continuationOptions, copyfrom.ContentBlock.ColumnOptions, copyfrom.OverflowAction);

            //becasue we are a continuation page, we have the same number style, so let's just register it with null
            this.DocumentLayout.RegisterPageNumbering(page, null);

            this.LayoutPageHeaderAndFooter();

            //Restore the context stack with the reference
            this.Context.StyleStack = orig;

            return page;
        }

        #endregion

        /// <summary>
        /// Called by LayoutEngineBase when a content component with a named page group is encountered.
        /// Updates _currentPageName so that continuation pages use the correct named @page pseudo-class,
        /// and retroactively patches the current (first) page's PositionOptions if it has no content yet.
        /// </summary>
        public virtual void OnPageNamePushed(string pageName)
        {
            if (string.IsNullOrEmpty(pageName)) return;

            bool isFirstPush = string.IsNullOrEmpty(_currentPageName);
            _currentPageName = pageName;

            if (isFirstPush)
            {
                // Retroactively apply the named @page pseudo-class style to the current (first) page.
                // This is safe here because PushPageSize fires before any child content is placed.
                var currentPage = this.DocumentLayout.CurrentPage;
                if (currentPage != null && !currentPage.IsClosed)
                {
                    var pageIndex = this.DocumentLayout.AllPages.Count - 1;
                    var effectiveStyle = GetEffectiveStyleForPage(pageName, pageIndex);
                    if (!ReferenceEquals(effectiveStyle, this.FullStyle))
                        currentPage.PositionOptions = effectiveStyle.CreatePostionOptions(false);
                }
            }
        }

        /// <summary>
        /// Called by LayoutEngineBase when a content component's named page group ends (PopPageSize).
        /// Resets _currentPageName so subsequent continuation pages revert to the unnamed @page style.
        /// </summary>
        public virtual void OnPageNamePopped(string pageName)
        {
            if (_currentPageName == pageName)
                _currentPageName = string.Empty;
        }

        /// <summary>
        /// Returns a style that applies @page pseudo-class overrides (:first, :left, :right) for the
        /// given page index on top of this.FullStyle, without mutating this.FullStyle.
        /// Uses _currentPageName (set by OnPageNamePushed) if this.FullStyle has no page name.
        /// Returns this.FullStyle directly when there are no applicable overrides.
        /// </summary>
        protected virtual Style GetEffectiveStyleForPage(int pageIndex)
        {
            var pageName = !string.IsNullOrEmpty(_currentPageName)
                ? _currentPageName
                : this.FullStyle.GetValue(StyleKeys.PageNameGroupKey, string.Empty);
            return GetEffectiveStyleForPage(pageName, pageIndex);
        }

        protected virtual Style GetEffectiveStyleForPage(string pageName, int pageIndex)
        {
            var pageStyle = this.DocumentLayout.DocumentComponent.GetPageStyle(pageName, pageIndex);
            if (!pageStyle.HasValues)
                return this.FullStyle;

            var effectiveStyle = new StyleFull();
            this.FullStyle.MergeInto(effectiveStyle);
            pageStyle.MergeInto(effectiveStyle);
            return effectiveStyle;
        }

        /// <summary>
        /// Returns position options for a continuation page, re-evaluating :left/:right pseudo-class margins
        /// for the specific document-absolute page index.
        /// </summary>
        protected virtual PDFPositionOptions GetContinuationPositionOptions(PDFLayoutPage copyfrom, int pageIndex)
        {
            var pageName = this.FullStyle.GetValue(StyleKeys.PageNameGroupKey, string.Empty);
            var pageStyle = this.DocumentLayout.DocumentComponent.GetPageStyle(pageName, pageIndex);

            if (!pageStyle.HasValues)
                return copyfrom.PositionOptions;

            // Clone the unmodified base style and merge the pseudo-class override on top.
            var contStyle = new StyleFull();
            this.FullStyle.MergeInto(contStyle);
            pageStyle.MergeInto(contStyle);

            return contStyle.CreatePostionOptions(false);
        }

        //
        // support methods
        //

        #region protected virtual void BuildNewPage(PDFPageSize pgsize, PDFPositionOptions options ...)

        /// <summary>
        /// Creates a new page with the specified options and adds it to the current layout
        /// </summary>
        /// <param name="pgsize"></param>
        /// <param name="options"></param>
        /// <param name="alley"></param>
        /// <param name="colcount"></param>
        /// <param name="action"></param>
        protected virtual PDFLayoutPage BuildNewPage(PageSize pgsize, PDFPositionOptions options, PDFColumnOptions colOpts, OverflowAction action)
        {
            PDFLayoutDocument doclayout = this.DocumentLayout;
            PDFLayoutPage pg = doclayout.BeginNewPage(this.Page, this, this.FullStyle, action);

            pg.InitPage(pgsize, options, colOpts, this.Context);
            
            return pg;
        }

        #endregion

        #region protected void LayoutPageContent()

        /// <summary>
        /// Lays out all the content for the page inc Headers and Footers
        /// </summary>
        protected void LayoutPageContent()
        {
            if (this.Context.ShouldLogMessage)
                this.Context.TraceLog.Add(TraceLevel.Message,LOG_CATEGORY, "Laying out the page component '" + this.Page.ID + "' at page index " + this.Context.DocumentLayout.CurrentPageIndex);

            this.LayoutPageHeaderAndFooter();
            //We have to push the arangement for this engine onto the page
            this.DoLayoutChildren();
            
        }

        #endregion

        #region private void LayoutPageHeaderAndFooter()

        /// <summary>
        /// Performs the layout of a single page, with header and footer generated and included as per the definition.
        /// Does not adjust the content size of the page
        /// </summary>
        protected void LayoutPageHeaderAndFooter()
        {
            ITemplate headtemplate = this.GetCurrentHeaderTemplate(this.DocumentLayout.CurrentPageIndex);
            ITemplate foottemplate = this.GetCurrentFooterTemplate(this.DocumentLayout.CurrentPageIndex);

            if (headtemplate != null)
            {
                PDFPageHeader header = new PDFPageHeader();
                //header.ElementName = "header";
                this.Page.AddGeneratedHeader(header, this.DocumentLayout.CurrentPageIndex);
                //Create the content inside the header component
                InstantiateTemplateForPage(header, headtemplate);

                Style head = header.GetAppliedStyle();
                if (null != head)
                    this.Context.StyleStack.Push(head);

                Style full = this.BuildHeaderFullStyle(header);

                this.DocumentLayout.CurrentPage.BeginHeader(header, full, this.Context);

                header.RegisterPreLayout(this.Context);
                bool wasLayingOut = _isLayingOutHeaderOrFooter;
                _isLayingOutHeaderOrFooter = true;
                try
                {
                    this.DoLayoutAChild(header);
                }
                finally
                {
                    _isLayingOutHeaderOrFooter = wasLayingOut;
                }
                header.RegisterLayoutComplete(this.Context);

                this.DocumentLayout.CurrentPage.EndHeader();

                if (null != head)
                    this.Context.StyleStack.Pop();

            }

            if (foottemplate != null)
            {
                PDFPageFooter footer = new PDFPageFooter();
                //footer.ElementName = "footer";
                this.Page.AddGeneratedFooter(footer, this.DocumentLayout.CurrentPageIndex);

                InstantiateTemplateForPage(footer, foottemplate);

                Style foot = footer.GetAppliedStyle();
                if (null != foot)
                    this.Context.StyleStack.Push(foot);

                Style full = this.BuildFooterFullStyle(footer);

                
                this.DocumentLayout.CurrentPage.BeginFooter(footer, full, this.Context);

                footer.RegisterPreLayout(this.Context);
                bool wasLayingOut = _isLayingOutHeaderOrFooter;
                _isLayingOutHeaderOrFooter = true;
                try
                {
                    this.DoLayoutAChild(footer);
                }
                finally
                {
                    _isLayingOutHeaderOrFooter = wasLayingOut;
                }
                footer.RegisterLayoutComplete(this.Context);

                this.DocumentLayout.CurrentPage.EndFooter();

            }
        }

        #endregion

        protected virtual Style BuildHeaderFullStyle(PDFPageHeader header)
        {
            return this.BuildFullStyle(header);
        }

        protected virtual Style BuildFooterFullStyle(PDFPageFooter footer)
        {
            return this.BuildFullStyle(footer);
        }

        #region protected virtual IPDFTemplate GetCurrentHeaderTemplate(int pageIndex)

        /// <summary>
        /// Gets the IPDFTemplate for the Header definition on this page
        /// </summary>
        /// <param name="pageIndex">The current page index in the document layout</param>
        /// <returns></returns>
        protected virtual ITemplate GetCurrentHeaderTemplate(int pageIndex)
        {
            return this.Page.Header;
        }

        #endregion

        #region protected virtual IPDFTemplate GetCurrentFooterTemplate(int pageIndex)

        /// <summary>
        /// Gets the IPDFTemplate for the Footer definition on the page
        /// </summary>
        /// <param name="pageIndex">The current page index in the document layout</param>
        /// <returns></returns>
        protected virtual ITemplate GetCurrentFooterTemplate(int pageIndex)
        {
            return this.Page.Footer;
        }

        #endregion

        #region protected virtual void InstantiateTemplateForPage(PDFLayoutTemplateComponent container, IPDFTemplate template)

        /// <summary>
        /// Creates a concrete instance of the correct template into the PDFLayoutTemplate component
        /// </summary>
        /// <param name="container">A non null instance of the layout template component to contain the generated template components</param>
        protected virtual void InstantiateTemplateForPage(LayoutTemplateComponent container, ITemplate template)
        {
            if (null == template)
                throw new ArgumentNullException("template");
            if (null == container)
                throw new ArgumentNullException("container");

            Rect avail =  this.DocumentLayout.CurrentPage.LastOpenBlock().CurrentRegion.TotalBounds;
            int pg = this.DocumentLayout.CurrentPageIndex;

            container.InstantiateTemplate(template, this.Context, avail, pg);
        }

        #endregion

        #region protected PDFPageNumbering GetPageNumbering(PDFStyle style)

        /// <summary>
        /// Gets the current page numbering style for this page
        /// </summary>
        /// <param name="style"></param>
        /// <returns></returns>
        protected PageNumberOptions GetPageNumbering(Style style)
        {
            return style.CreatePageNumberOptions();
        }

        
        #endregion

        #region protected PDFPageSize GetPageSize(PDFStyle style)

        /// <summary>
        /// Gets the current page size style for this page
        /// </summary>
        /// <param name="style"></param>
        /// <returns></returns>
        protected PageSize GetPageSize(Style style)
        {
            return style.CreatePageSize();
        }

        #endregion



    }
}
