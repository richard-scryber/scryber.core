using Scryber.Components;
using Scryber.Drawing;

namespace Scryber.PDF.Layout;

/// <summary>
/// Engine for laying out a Table Cell. Defaults to main LayoutEnginePanel behaviour, 
/// </summary>
public class LayoutEngineTableCell : LayoutEnginePanel
{

    public LayoutEngineTableCell(ContainerComponent container, IPDFLayoutEngine parent) : base(container, parent)
    {
        
    }

    /// <summary>
    /// Set by the table engine when the cell is in a row that can split across pages: the cell's content
    /// overflows (into the next piece of the row) rather than being clipped, as cells are by default.
    /// </summary>
    public bool ContinuesAcrossRowPieces { get; set; }

    protected override PDFPositionOptions AdjustPositionOptions(PDFPositionOptions pos)
    {
        pos = base.AdjustPositionOptions(pos);
        if (this.ContinuesAcrossRowPieces && pos.OverflowAction != OverflowAction.NewPage)
        {
            //The options can be shared with other cells that have the same style, so change a copy
            pos = pos.Clone();
            pos.OverflowAction = OverflowAction.NewPage;
        }
        return pos;
    }
    
}