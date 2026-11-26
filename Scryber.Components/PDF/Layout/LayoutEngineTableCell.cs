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
    /// Set by the table engine when the cell is in a row that can split across pages: the cell's own content
    /// overflows (into the next piece of the row) rather than being clipped, as cells are by default.
    /// </summary>
    public bool ContinuesAcrossRowPieces { get; set; }

    /// <summary>
    /// True if the block was made by the engine of a cell in a row that can split, so content that overflows it
    /// carries on into the next piece of the row - unless it is inside a block with a fixed height, which the cell
    /// clips as before. Used by the clipping checks (LayoutEngineBase.GetClippingBlock and LayoutEngineText).
    /// </summary>
    internal static bool IsSplitRowCell(PDFLayoutBlock block)
    {
        return block.Engine is LayoutEngineTableCell cell && cell.ContinuesAcrossRowPieces;
    }
    
}