using System;
using Scryber.Components;
using Scryber.Drawing;
using Scryber.Html.Components;
using Scryber.Styles;

namespace Scryber.PDF.Layout
{
    /// <summary>
    /// The caption of a table (the html caption element). It is laid out as a block just above the table, in the same
    /// region, as wide as the table - so it can hold any content - with its text centred by default.
    /// </summary>
    /// <remarks>
    /// The width of a table with no set width is only known once its rows are laid out (each column is as wide as its
    /// widest cell), but the caption comes first. So the caption is laid out in the width the table is laid out in, and
    /// the table is then made at least as wide as the caption's content (as in a browser). The caption block is then
    /// made the width of the table, with its content moved to keep its alignment.
    /// </remarks>
    public partial class LayoutEngineTable
    {
        private HTMLTableCaption _caption;
        private PDFLayoutBlock _captionBlock;
        private Unit _captionLayoutWidth;
        private Unit? _finalTableWidth;

        /// <summary>
        /// Returns the (first, visible) caption of the table, or null.
        /// </summary>
        protected virtual HTMLTableCaption GetCaption()
        {
            if (this.Table is IContainerComponent container && container.HasContent)
            {
                foreach (IComponent child in container.Content)
                {
                    if (child is HTMLTableCaption caption && caption.Visible)
                        return caption;
                }
            }
            return null;
        }

        /// <summary>
        /// Lays out the caption, if there is one, as a block above the table, in the width the table is laid out in.
        /// </summary>
        private void LayoutCaption(PDFPositionOptions tablepos)
        {
            if (this.Context.IsMeasuring)
                return;

            var caption = this.GetCaption();
            if (null == caption)
                return;

            PDFLayoutRegion region = this.CurrentBlock.CurrentRegion;
            Unit width = tablepos.Width.HasValue
                ? tablepos.Width.Value
                : region.TotalBounds.Width - (tablepos.Margins.Left + tablepos.Margins.Right);

            _caption = caption;
            _captionLayoutWidth = width;
            try
            {
                this.DoLayoutAChild(caption);
            }
            finally
            {
                _caption = null;
                //laying out the caption (a child of this engine) can stop the engine's own layout - the table carries on
                this.ContinueLayout = true;
            }

            //The caption may have run onto a new page: carry on where layout is now
            this.CurrentBlock = this.Context.DocumentLayout.CurrentPage.LastOpenBlock();
            if (this.CurrentBlock.CurrentRegion != null && this.CurrentBlock.CurrentRegion.HasOpenItem)
                this.CurrentBlock.CurrentRegion.CloseCurrentItem();

            PDFLayoutRegion after = this.CurrentBlock.CurrentRegion;
            _captionBlock = (after.Contents.Count > 0 ? after.Contents[after.Contents.Count - 1] : null) as PDFLayoutBlock;
            if (null != _captionBlock && _captionBlock.Owner != caption)
                _captionBlock = null;
        }

        /// <summary>
        /// The caption is given the width of the table (as the table is laid out), and the table's margin on the left.
        /// </summary>
        protected override Style BuildFullStyle(Component forComponent)
        {
            Style full = base.BuildFullStyle(forComponent);
            if (null != _caption && forComponent == _caption && !full.Immutable)
            {
                full.Size.Width = _captionLayoutWidth;
                var tablepos = this.FullStyle.CreatePostionOptions(this.Context.PositionDepth > 0);
                if (tablepos.Margins.Left > Unit.Zero)
                    full.Margins.Left = tablepos.Margins.Left;
            }
            return full;
        }

        /// <summary>
        /// A table with no set width is as wide as its content: make it at least as wide as the content of its caption,
        /// sharing the difference between its columns. Returns the width of the table.
        /// </summary>
        private Unit WidenForCaption(Unit[] finalwidths, Unit tableWidth)
        {
            _finalTableWidth = tableWidth;
            if (null == _captionBlock || finalwidths.Length == 0)
                return tableWidth;

            Unit captionContent = CaptionContentWidth(_captionBlock);
            if (captionContent > _captionLayoutWidth)
                captionContent = _captionLayoutWidth;

            if (captionContent > tableWidth)
            {
                int widen = 0;
                for (int i = 0; i < finalwidths.Length; i++)
                    if (!_widths[i].Explicit) widen++;
                bool all = widen == 0;
                if (all) widen = finalwidths.Length;

                Unit extra = (captionContent - tableWidth) / widen;
                for (int i = 0; i < finalwidths.Length; i++)
                {
                    if (all || !_widths[i].Explicit)
                        finalwidths[i] += extra;
                }
                tableWidth = captionContent;
            }

            _finalTableWidth = tableWidth;
            return tableWidth;
        }

        /// <summary>
        /// The width of the content of the caption: its widest line or block.
        /// </summary>
        private static Unit CaptionContentWidth(PDFLayoutBlock caption)
        {
            Unit w = Unit.Zero;
            foreach (PDFLayoutRegion col in caption.Columns)
            {
                foreach (PDFLayoutItem item in col.Contents)
                {
                    Unit iw = item.Width;
                    if (item is PDFLayoutLine line)
                        iw = line.Width;
                    w = Unit.Max(w, iw);
                }
            }
            var pos = caption.Position;
            return w + pos.Padding.Left + pos.Padding.Right;
        }

        /// <summary>
        /// Makes the caption block the width of the table, moving its content to keep its alignment
        /// (centred by default) over the table.
        /// </summary>
        private void AlignCaptionToTable()
        {
            if (null == _captionBlock || !_finalTableWidth.HasValue)
                return;

            var pos = _captionBlock.Position;
            Unit margins = pos.Margins.Left + pos.Margins.Right;
            Rect total = _captionBlock.TotalBounds;
            Unit current = total.Width - margins;
            Unit target = _finalTableWidth.Value + pos.Padding.Left + pos.Padding.Right;
            if (target >= current)
                return;

            Unit diff = current - target;
            HorizontalAlignment align = pos.HAlign ?? HorizontalAlignment.Left;
            Unit shift = align == HorizontalAlignment.Center ? diff / 2 : (align == HorizontalAlignment.Right ? diff : Unit.Zero);

            total.Width = target + margins;
            _captionBlock.TotalBounds = total;
            _captionBlock.Size = total.Size;

            foreach (PDFLayoutRegion col in _captionBlock.Columns)
            {
                Rect bounds = col.TotalBounds;
                bounds.X -= shift;
                col.TotalBounds = bounds;
            }
        }
    }
}
