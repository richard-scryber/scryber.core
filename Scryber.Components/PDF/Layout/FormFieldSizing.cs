using Scryber.Drawing;
using Scryber.Styles;

namespace Scryber.PDF.Layout
{
    /// <summary>
    /// Sizing shared by the form field layout engines (inputs, selects and buttons).
    /// </summary>
    internal static class FormFieldSizing
    {
        /// <summary>
        /// A field that fills the width of its container (a flex column item, stretched by the default align-items) has
        /// no width of its own, but the field engines size themselves from an explicit width or their content. So the
        /// width available in the containing region, less the field's margins, is set as its width before it is laid
        /// out - as a browser stretches an input or button in a flex column. A field with a width is left alone.
        /// </summary>
        /// <param name="full">The full style of the field, that its engine is laying it out with</param>
        /// <param name="layout">The document layout, whose last open block contains the field</param>
        /// <returns>True if the width was set</returns>
        public static bool ApplyFillWidth(Style full, PDFLayoutDocument layout)
        {
            if (null == full || null == layout || null == layout.CurrentPage)
                return false;

            var pos = full.CreatePostionOptions(false);
            if (!pos.FillWidth || pos.Width.HasValue)
                return false;

            var region = layout.CurrentPage.LastOpenBlock()?.CurrentRegion;
            if (null == region)
                return false;

            var available = region.TotalBounds.Width - (pos.Margins.Left + pos.Margins.Right);
            if (available <= Unit.Zero)
                return false;

            if (pos.MaximumWidth.HasValue && available > pos.MaximumWidth.Value)
                available = pos.MaximumWidth.Value;
            if (pos.MinimumWidth.HasValue && available < pos.MinimumWidth.Value)
                available = pos.MinimumWidth.Value;

            full.Size.Width = available;
            return true;
        }
    }
}
