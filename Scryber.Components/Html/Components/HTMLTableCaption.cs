using System;
using Scryber.Drawing;
using Scryber.Styles;

namespace Scryber.Html.Components
{
    /// <summary>
    /// The html caption element of a table. It is laid out as a block above the table (or below it, with
    /// caption-side: bottom), as wide as the table, with its text centred - and can hold any flow content.
    /// </summary>
    [PDFParsableComponent("caption")]
    public class HTMLTableCaption : Scryber.Html.Components.HTMLDiv
    {
        public HTMLTableCaption() : this(HTMLObjectTypes.TableCaption)
        { }

        protected HTMLTableCaption(ObjectType type) : base(type)
        { }

        /// <summary>
        /// Captions are centred by default, as in a browser
        /// </summary>
        protected override Style GetBaseStyle()
        {
            var style = base.GetBaseStyle();
            style.Position.HAlign = HorizontalAlignment.Center;
            return style;
        }
    }
}
