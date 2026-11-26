using System;
using System.Collections.Generic;

namespace Scryber.PDF.Layout
{
    /// <summary>
    /// A block on an earlier page (or earlier on this page) that has been re-opened for more layout,
    /// with PDFLayoutDocument.ReEnter. While it is open, its page is the current page.
    /// Return (or Dispose) closes it again and goes back to the page that was current before.
    /// </summary>
    /// <remarks>
    /// This lets layout go back to an earlier page - for example to lay out the next cell of a table row
    /// that has already been carried onto later pages - using the normal layout engines, so everything in it
    /// breaks, and links, fields and page numbers are registered, as on any other page.
    /// </remarks>
    public sealed class PDFLayoutReEntry : IDisposable
    {
        private readonly PDFLayoutDocument _doc;
        private List<PDFLayoutBlock> _opened;
        private bool _returned;

        /// <summary>The page that was re-entered, and is now current.</summary>
        public PDFLayoutPage Page { get; private set; }

        /// <summary>The block that was re-opened, which layout carries on in.</summary>
        public PDFLayoutBlock Block { get; private set; }

        /// <summary>The page that was current before, and will be current again after Return.</summary>
        public PDFLayoutPage ReturnToPage { get; private set; }

        internal int ReturnToPageIndex { get; private set; }

        /// <summary>The blocks re-opened, from the innermost (Block) outwards.</summary>
        internal IReadOnlyList<PDFLayoutBlock> OpenedBlocks { get { return _opened; } }

        /// <summary>True if the page itself was closed, and so is closed again on Return.</summary>
        internal bool ReOpenedPage { get; private set; }

        /// <summary>True once Return has been called.</summary>
        public bool HasReturned { get { return _returned; } }

        internal PDFLayoutReEntry(PDFLayoutDocument doc, PDFLayoutPage page, PDFLayoutBlock block, PDFLayoutPage returnTo, int returnToIndex)
        {
            _doc = doc;
            Page = page;
            Block = block;
            ReturnToPage = returnTo;
            ReturnToPageIndex = returnToIndex;
            _opened = new List<PDFLayoutBlock>();
        }

        internal void SetOpened(List<PDFLayoutBlock> opened, Scryber.Drawing.Size[] closedSizes, bool reopenedPage)
        {
            _opened = opened;
            ClosedSizes = closedSizes;
            ReOpenedPage = reopenedPage;
        }

        /// <summary>The size of each re-opened block (in the order of OpenedBlocks) when it was re-opened.</summary>
        internal Scryber.Drawing.Size[] ClosedSizes { get; private set; }

        /// <summary>
        /// Closes the re-opened blocks (and the page, if it was closed) and makes the page that was current
        /// before current again. Calling it more than once does nothing.
        /// </summary>
        public void Return()
        {
            if (_returned)
                return;
            _returned = true;
            _doc.Return(this);
        }

        void IDisposable.Dispose()
        {
            this.Return();
        }

        public override string ToString()
        {
            return "Re-entry of " + this.Block + " on page " + this.Page.PageIndex;
        }
    }
}
