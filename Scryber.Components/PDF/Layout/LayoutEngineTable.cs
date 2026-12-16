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
using System.Diagnostics;
using System.Linq;
using System.Text;
using Scryber.Drawing;
using Scryber.Styles;
using Scryber.Components;
using Scryber.Html.Components;

namespace Scryber.PDF.Layout
{
    public partial class LayoutEngineTable : LayoutEngineBase
    {
        private const string TableEngineLogCategory = "Table Layout Engine 3";

        private TableGrid _tbl;
        private CellDimension[] _widths;
        private CellDimension[] _heights;
        private Style[] _rowfullstyles, _rowappliedstyles;

        /// <summary>
        /// A grid of cell references that maps to the table structure, including content cells and empty cells that are occupied by rowspans and colspans. This is used to track the layout of cells and ensure proper handling of spanned cells.
        /// </summary>
        private CellContentReference[,] _cellContents;
        private TableReference _tblRef;
        private PDFLayoutBlock _rowblock;
        private int _rowIndex = -1;

        /// <summary>
        /// The colgroup/col definitions found as direct children of the table, in document order, each
        /// with its ColumnOffset already assigned. Lazily built once per table layout by
        /// GetColumnDefinitions(). Null-checked via a separate "built" flag because an empty list is a
        /// valid (and common) result for a table with no colgroup/col content.
        /// </summary>
        private List<HTMLColBase> _columnDefinitions;
        private bool _columnDefinitionsBuilt;

        Unit _rowOffset = Unit.Zero;

        protected TableGrid Table
        {
            get { return _tbl; }
        }


        protected TableReference AllCells
        {
            get { return _tblRef; }
        }
        
        protected bool IsInNotSplittingBlock { get; set; }

        public LayoutEngineTable(TableGrid table, IPDFLayoutEngine parent)
            : base(table, parent)
        {
            this._tbl = table;
        }

        protected override void DoLayoutComponent()
        {
            
            try
            {
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Begin(TraceLevel.Verbose, TableEngineLogCategory, "Beginning layout of '" + this.Table.UniqueID + "' as a table component");

                this.ContinueLayout = true;
                this.CurrentBlock = this.Context.DocumentLayout.CurrentPage.LastOpenBlock();
                if (this.CurrentBlock.CurrentRegion != null && this.CurrentBlock.CurrentRegion.HasOpenItem)
                    this.CurrentBlock.CurrentRegion.CloseCurrentItem();

                this.IsInNotSplittingBlock = !this.CanOverflowFromCurrentRegion(this.CurrentBlock.CurrentRegion);

                PDFPositionOptions tablepos = this.FullStyle.CreatePostionOptions(this.Context.PositionDepth > 0);

                //fix for width - if we have an explicit width, then we should fill it.
                if (tablepos.Width.HasValue)
                    tablepos.FillWidth = true;

                if (this.IsInNotSplittingBlock == false && (tablepos.Height.HasValue || tablepos.MinimumHeight.HasValue))
                {
                    var required = Unit.Zero;
                    if (tablepos.MinimumHeight.HasValue)
                        required = tablepos.MinimumHeight.Value;
                    if(tablepos.Height.HasValue && tablepos.Height.Value > required)
                        required = tablepos.Height.Value;
                    
                    //Let's look at this.
                    var availableH = this.CurrentBlock.CurrentRegion.AvailableHeight;

                    if (availableH < required)
                    {
                        var newRegion = this.CurrentBlock.CurrentRegion;
                        var newBlock = this.CurrentBlock;
                        var newPage = false;
                        var moved = this.MoveToNextRegion(required, ref  newRegion, ref newBlock, out newPage);

                        // KNOWN BUG (not fixed here, deliberately deferred): MoveToNextRegion can
                        // return true while the block it hands back via the ref param is already
                        // closed - confirmed by reproduction (a single-column Page, explicit
                        // height table with a spacer pushing it near the bottom) that crashed with
                        // "Cannot alter the layout of a block that has been closed" inside
                        // BeginNewContainerBlock -> LastOpenBlock(), immediately after a call here
                        // that reported moved=true. The real fix belongs inside MoveToNextRegion
                        // itself (it should never report success with a closed block) - this
                        // IsClosed guard is a defensive workaround at the call site, not a fix.
                        if (moved && newBlock != null && !newBlock.IsClosed)
                        {
                            this.CurrentBlock = newBlock;
                        }
                        else
                        {
                            //cannot continue
                            return;
                        }
                    }
                    
                }
                

                int rowcount, columncount;
                this.BuildStyles(out rowcount, out columncount);
                this.ApplyTableBorderModel(rowcount, columncount);

                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Styles Built with " + rowcount + " rows, and " + columncount + " columns");

                this.Context.PerformanceMonitor.Begin(PerformanceMonitorType.Table_Build_Process);

                //A caption is laid out as a block just above the table, as wide as the table
                this.LayoutCaption(tablepos);

                PDFLayoutBlock tableBlock = this.CurrentBlock.BeginNewContainerBlock(this.Table, this, this.FullStyle, tablepos.DisplayMode);

                Rect available = this.CalculateTableSpace(tableBlock, tablepos);

                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Calculated Table Space to " + available);

                available.X = 0;

                this.BuildReferenceGrid(rowcount, columncount, tablepos, available, tableBlock);

                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Built reference grid");

                this.CalcExplicitSizes(rowcount,columncount);
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Calculated explicit sizes");

                this.CalculateUnassignedWidths();
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Calculated Unassigned Widths");

                this.Context.PerformanceMonitor.End(PerformanceMonitorType.Table_Build_Process);

                this.DoLayoutTableRows();
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Laid out the rows");

                // Adjust rowspan cells to their full height
                this.AdjustRowspanCellHeights();
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Adjusted rowspan cell heights");

                //TODO: Reassess the required widths of columns in the entire table.

                this.PushConsistentCellWidths();
                this.AlignCaptionToTable();
                this.PushRepeatingRowHeaderHeight();

                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Pushed Widths and repeating row heights");


                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.End(TraceLevel.Verbose, TableEngineLogCategory, "Completed the layout of '" + this.Table.UniqueID + "' as a table component");
                else if (this.Context.ShouldLogVerbose)
                    this.Context.TraceLog.Add(TraceLevel.Verbose, TableEngineLogCategory, "Completed the layout of '" + this.Table.UniqueID + "' as a table component");

                this.Context.PerformanceMonitor.End(PerformanceMonitorType.Table_Build_Process);
            }
            catch (PDFLayoutException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new PDFLayoutException(string.Format(Errors.CouldNotLayoutGridCells, this.Table.ID, ex.Message), ex);
            }
        }

        //
        // actual table layout
        //

        #region private void DoLayoutTableRows()

        /// <summary>
        /// For each of the rows in this engines table - starts it's layout
        /// </summary>
        private void DoLayoutTableRows()
        {
            int index = 0;
            foreach (TableRow row in this.Table.Rows)
            {
                if (row.Visible == false)
                    continue;
                

                _rowIndex = index;
                this.DoLayoutTableRow(row, index, false);

                //check that we should keep going, or we have just run out of space
                if (!this.ContinueLayout)
                    return;

                index++;
            }
        }

        #endregion



        private HashSet<TableRow> _countedRows;

        #region private PDFUnit DoLayoutTableRow(PDFTableRow row, int index)

        /// <summary>
        /// Lays out an individual table row
        /// </summary>
        /// <param name="row">The row to lay out</param>
        /// <param name="index">The index of the row in the table</param>
        /// <returns></returns>
        private Unit DoLayoutTableRow(TableRow row, int index, bool repeating)
        {
            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Begin(TraceLevel.Debug, TableEngineLogCategory, "Laying out the table row with index " + index);

            PDFLayoutBlock tableblock = this.AllCells.CurrentGrid.TableBlock;
            
            //Check we can continue
            if (tableblock.IsClosed)
            {
                tableblock.ReOpen();
                //throw new InvalidOperationException("Table block already closed, has the cell overflowed");
            }

            RowReference rowRef = _tblRef.AllRows[index];

            //The styles at the level of the table, for laying out header rows on a new page if this row splits
            StyleStack tableLevelStyles = (!repeating && null == _split && !this.Context.IsMeasuring) ? this.Context.StyleStack.Clone() : null;

            Style rowStyle = rowRef.FullStyle;
            this.Context.StyleStack.Push(rowRef.AppliedStyle);


            if (row.Visible == false || rowStyle.GetValue(StyleKeys.PositionDisplayKey, DisplayMode.Block) == DisplayMode.Invisible)
                return Unit.Zero;

            if (repeating) //for repeating rows we hold it in the grid
            {
                rowRef = rowRef.Clone();
                this.AllCells.CurrentGrid.HeaderRows.Add(rowRef);
            }
            else
            {
                //Counters on the row (counter-increment and counter-reset) are only updated once for the row, even if it is laid out again
                if (null == _countedRows)
                    _countedRows = new HashSet<TableRow>();

                if (!this.Context.IsMeasuring && _countedRows.Add(row))
                    this.EnsureCounterUpdatesForStyle(rowStyle);
            }
                           

            


            PDFArtefactRegistrationSet artefacts = null;
            if (!repeating && !this.Context.IsMeasuring)
                artefacts = row.RegisterLayoutArtefacts(this.Context, rowStyle);


            //create the row block and region and hold a reference in the ivar _rowblock

            PDFPositionOptions rowpos = rowStyle.CreatePostionOptions(this.Context.PositionDepth > 0);

            this._rowblock = tableblock.BeginNewContainerBlock(row, this, rowStyle, rowpos.DisplayMode);

            //The row block is kept together by the usual overflow (it moves whole). A row that can split is laid out
            //in pieces by this engine instead (LayoutEngineTable_RowSplit), which takes the overflow before that.
            this._rowblock.OverflowSplit = OverflowSplit.Never;

            rowRef.Block = this._rowblock;

            bool canSplit = null != tableLevelStyles && this.CanSplitRow(index, repeating, tableblock);

            //Set the height to the page height and then we can move it after if it's too big for the height, unless it's explicit.
            //A row that can split is given the space left on the page, so a cell that does not fit overflows into the next piece.

            Unit pageHeight = this.Context.DocumentLayout.CurrentPage.Height;
            Unit h = pageHeight;// block.AvailableBounds.Height;

            if (_heights[index].Explicit)
                h = _heights[index].Size;
            else if (canSplit)
            {
                h = Unit.Max(Unit.Zero, this.AllCells.CurrentGrid.AvailableSpace.Height - _rowOffset);
                //Rows (and cells) clip by default, so content never runs past them. A row that can split lets its
                //content overflow instead, so it reaches TryContinueInNextPiece and carries on in the next piece.
                rowpos.OverflowAction = OverflowAction.NewPage;
            }
            Unit w = tableblock.AvailableBounds.Width;
            Unit y = _rowOffset;

            Rect totalbounds = new Rect(Unit.Zero, y, w, h);

            PDFColumnOptions rowOpts = new PDFColumnOptions() { AlleyWidth = Unit.Zero, AutoFlow = false, ColumnCount = this.AllCells.TotalColumnCount };
            this._rowblock.InitRegions(totalbounds, rowpos, rowOpts, this.Context);

            if (canSplit)
                this.BeginRowSplitState(row, index, rowStyle, rowpos, tableLevelStyles, this._rowblock, h);

            //Layout the inner cells
            PDFLayoutPage rowStartPage = canSplit ? this._rowblock.GetLayoutPage() : null;
            Unit rowHeight;
            try
            {
                rowHeight = DoLayoutRowCells(row, index, repeating);
            }
            catch
            {
                if (canSplit)
                    this.ClearRowSplit();
                throw;
            }
            bool wasSplit = canSplit && null != _split && _split.IsSplit;

            //A block the table is in (an avoid block, or the row of an outer table) moved whole to a new page while
            //this row was laid out, taking the table with it: the grid has the space of the new page now.
            if (canSplit && !wasSplit && null != _split && !_split.MovedWhole && null != this._rowblock
                && this._rowblock.GetLayoutPage() != rowStartPage)
            {
                this.AllCells.CurrentGrid.AvailableSpace = this.AllCells.CurrentGrid.TableBlock.AvailableBounds;
            }

            //Refresh the reference to the current block (just in case)
            tableblock = this.AllCells.CurrentGrid.TableBlock;
            tableblock.CurrentRegion.CloseCurrentItem();

            //Have we extended beyond the boundaries available - and could moving help?
            //A row that is already the first row of a grid at the top of its page or column would only be
            //moved again, page after page, so it stays where it is (and is reported as cut off below).
            if (rowHeight > this.AllCells.CurrentGrid.AvailableSpace.Height - _rowOffset 
                && !wasSplit
                && this.AllCells.CurrentGrid.Position.OverflowAction != OverflowAction.Clip
                && !(index == this.AllCells.CurrentGrid.StartRowIndex && IsFirstInItsPageOrColumn(this.AllCells.CurrentGrid.TableBlock)))
            {
                if (repeating)
                    throw new ArgumentOutOfRangeException("repeating", "Cannot fit all repeating rows within the available height");

                PDFLayoutBlock origparent = this.CurrentBlock;
                PDFLayoutRegion origregion = origparent.CurrentRegion;
                PDFLayoutBlock origtable = tableblock;
                PDFLayoutBlock origRow = this._rowblock;

                //A table that should not be split (break-inside: avoid), or that is inside a block that should not be,
                //moves once, whole, to the next page or column - with that block. If it has already moved, or it already
                //starts at the top of one, moving cannot help - it is taller than the space - so it splits between rows
                //like any other table (as Chrome does).
                bool movedWhole = false;
                if (!this.CanSplitTable() || (!this._splitDespiteAvoid && HasAvoidAncestorThatWouldMove(origtable)))
                {
                    if (!IsFirstInItsPageOrColumn(origtable) && this.MoveFullTableToNextRegion())
                    {
                        movedWhole = true;
                        _rowOffset += rowHeight;
                        Rect avail = this.AllCells.CurrentGrid.TableBlock.AvailableBounds;
                        //avail.Height = avail.Height - _rowOffset;
                        this.AllCells.CurrentGrid.AvailableSpace = avail;
                    }
                    else
                    {
                        //From here on the table splits, here and on every page after, so its blocks must say so.
                        this._splitDespiteAvoid = true;
                        origtable.OverflowSplit = OverflowSplit.Any;

                        if (this.Context.ShouldLogMessage)
                            this.Context.TraceLog.Add(TraceLevel.Message, TableEngineLogCategory, DescribeComponent(this.CounterComponent) + " (or the block it is in) should not break across pages, but is taller than the space on a page, so it is split between rows from row " + (index + 1));
                    }
                }

                if (movedWhole)
                {
                    //Done above
                }
                else if (this.StartNewTableInAnotherRegion(origRow, index))
                {
                    //origregion.AddToSize(origtable);
                    Style origRowStlye = this.StyleStack.Pop();
                    _rowOffset = 0;
                    Unit repeath = this.DoLayoutRepeatingRows(index);

                    //The rows of a rowspan group move with the group - unless its first row has split across pages,
                    //and is no longer one block to move.
                    if(IsRowSpannedFromPreviousRow(index) && null == GetSplitRowLastPiece(GetRowspanGroupStart(index - 1)))
                    {
                        // Handle rowspan groups when rows overflow
                        // If a row with rowspan > 1 overflows, ensure all affected rows move together
                        var oldRegion = origtable.CurrentRegion;
                        var newRegion = AllCells.CurrentGrid.TableBlock.CurrentRegion;
                        int startRowspanGroup = GetRowspanGroupStart(index - 1); // Get the starting row index of the rowspan group that includes the previous row
                        Unit movedHeight = this.MovePreviousRows(startRowspanGroup, index, oldRegion, newRegion, repeath);
                        _rowOffset += movedHeight; // Adjust the offset for the moved rows
                        repeath += movedHeight; // Add the moved height to the repeating rows offset, so the last row that was moved to the new region is in the correct place.
                    
                        //If after moving the previous rows we find that we have only rows that are part of the repeating header, 
                        //then we can hide the original rows above to avoid duplicate content.
                        if(startRowspanGroup > 0 && IsOnlyRepeatingHeadersAbove(startRowspanGroup))
                        {
                            HideRowsAbove(startRowspanGroup);
                        }
                    }

                    _rowOffset += origRow.Height;
                    origRow.Offset(0, repeath);

                    
                    
                    this.StyleStack.Push(origRowStlye);
                }
                else
                {
                    this.AllCells.SetRowCount(index, true);
                    (origRow.Parent as PDFLayoutBlock).CurrentRegion.RemoveItem(origRow);
                    LogLostContentMessage(this.Context, origtable, DescribeComponent(this.CounterComponent) + " has filled the space available and cannot carry on onto a new page or column, so row " + (index + 1) + " onwards is not laid out.");
                    this.ContinueLayout = false;
                }
            }
            else
            {
                //block.CurrentRegion.AddToSize(this._rowblock);
                _rowOffset += rowHeight;
            }

            //Rows are not split across pages yet, so a row that still runs past the bottom of the space
            //(after any move to a new page) is cut off there. Say so, rather than lose it silently.
            if (this.ContinueLayout && !repeating
                && _rowOffset > this.AllCells.CurrentGrid.AvailableSpace.Height
                && this.AllCells.CurrentGrid.Position.OverflowAction != OverflowAction.Clip)
            {
                LogLostContentMessage(this.Context, rowRef.Block, "Row " + (index + 1) + " of " + DescribeComponent(this.CounterComponent) + " is taller than the space left for it on the page, even after moving to a new page, so it is cut off at the bottom of the page and the rest of it is not shown.");
            }

            if (canSplit)
                this.ClearRowSplit();

            this._rowblock = null;

            //complete the row layout with registration, closing the artefacts and poping the style stack

            if (this.ContinueLayout)
                RegisterChildLayout(row);

            if (null != artefacts)
                row.CloseLayoutArtefacts(this.Context, artefacts, rowStyle);


            this.Context.StyleStack.Pop();

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.End(TraceLevel.Debug, TableEngineLogCategory, "Completed Layout of the table row with index " + index);

            return rowHeight;
        }

        #endregion

        private bool IsOnlyRepeatingHeadersAbove(int startRowIndex)
        {
            if(null == this.AllCells.RepeatRows || this.AllCells.RepeatRows.Count == 0)
                return false; // No repeating rows at all, so we know rows above are only repeating headers

            for (int i = 0; i < startRowIndex; i++)
            {
                if (!this.AllCells.RepeatRows.Any(r => r.RowIndex == i))
                    return false; // Found a row above that is not a repeating header
            }
            return true; // All rows above are repeating headers
        }

        private void HideRowsAbove(int startRowIndex)
        {
            for (int i = 0; i < startRowIndex; i++)
            {
                RowReference rowRef = this.AllCells.AllRows[i];
                if (rowRef.Block != null)
                {
                    rowRef.Block.ExcludeFromOutput = true; // Hide the original rows above to avoid duplicate content
                }
            }
        }

        /// <summary>
        /// Determines if the specified row is part of a rowspan that was initiated
        /// in a previous row. For example, if row 0 has a cell with rowspan=3,
        /// then rows 1 and 2 return true for this method.
        /// </summary>
        /// <param name="rowindex">The row index to check</param>
        /// <returns>True if this row is spanned by cells from previous rows</returns>
        private bool IsRowSpannedFromPreviousRow(int rowindex)
        {
            if (rowindex <= 0)
                return false;

            // Check if any column in this row is occupied by a rowspan from a previous row
            for (int colIndex = 0; colIndex < this.AllCells.TotalColumnCount; colIndex++)
            {
                CellReference currentCell = this.AllCells.AllCells[rowindex, colIndex];
                if (currentCell != null && currentCell.Type == CellContentType.SpannedRow)
                {
                    // This cell is part of a rowspan
                    return true;
                    
                }
            }
            return false;
        }


        /// <summary>
        /// Gets the starting row index of the rowspan group that includes the specified row.
        /// If the row is part of a rowspan initiated in a previous row, returns that previous row's index.
        /// Otherwise returns the current row index.
        /// </summary>
        /// <param name="rowindex">The row index to check</param>
        /// <returns>The starting row index of the rowspan group</returns>
        private int GetRowspanGroupStart(int rowindex)
        {
            int groupStart = rowindex;
            
            // Look backwards to find if this row is part of a rowspan from a previous row
            for (int prevRowIndex = rowindex; prevRowIndex >= 0; prevRowIndex--)
            {
                bool hasRowspanFromThisRow = false;
                RowReference prevRow = this.AllCells.AllRows[prevRowIndex];
                
                for (int colIndex = 0; colIndex < this.AllCells.TotalColumnCount; colIndex++)
                {
                    CellReference cell = prevRow[colIndex];
                    if(cell.Type == CellContentType.SpannedRow)
                    {
                        hasRowspanFromThisRow = true;
                        int rowStartFromAbove = GetStartingRowForRowSpanFromAbove(prevRowIndex, colIndex);
                        if(rowStartFromAbove < groupStart)
                            groupStart = rowStartFromAbove;  

                        //TODO: Check if this row has a row span on it.
                        // If so, we need to check if that row span is from a previous row as well, 
                        // and if so we need to move the group start back to the start of that rowspan as well.
                        // repeat the process until we have found the original starting row of the rowspan group that is affecting our target row. 
                        // This will ensure that when we move a row that is part of a rowspan group, we move the entire group together, and not just the individual row.
                        // If it is zero then we have to move the entire grid, 
                        // but if it's greater than zero then we just need to move the rows from that starting row down to our target row.
                    }
                    
                }
                
                if (!hasRowspanFromThisRow)
                    break; // No rowspan from this previous row affects our target row
            }

            if(groupStart < rowindex && this.IsRowSpannedFromPreviousRow(groupStart))
                groupStart = GetRowspanGroupStart(groupStart); // Check if the found group start is itself part of a previous rowspan group
            
            return groupStart;
        }

        private int GetStartingRowForRowSpanFromAbove(int prevRowIndex, int colIndex)
        {
            while(prevRowIndex >= 0)
            {
                var cellAbove = this.AllCells.AllCells[prevRowIndex, colIndex];
                if (cellAbove != null && cellAbove.Type == CellContentType.Content && cellAbove.RowSpan > 1)
                {
                    return prevRowIndex;
                }
                prevRowIndex--; // Move up to check for row spans that might be causing this empty cell
            }
            return -1; // No spanning cell found above
        }

        /// <summary>
        /// Gets the ending row index of the rowspan group that includes the specified row.
        /// If the row contains cells with rowspan > 1, returns the end of that span.
        /// </summary>
        /// <param name="rowindex">The row index to check</param>
        /// <returns>The ending row index of the rowspan group (inclusive)</returns>
        private int GetRowspanGroupEnd(int rowindex)
        {
            int groupEnd = rowindex;
            RowReference currentRow = this.AllCells.AllRows[rowindex];
            
            // Check all cells in this row to find how far their rowspans extend
            for (int colIndex = 0; colIndex < this.AllCells.TotalColumnCount; colIndex++)
            {
                CellReference cell = currentRow[colIndex];
                if (cell != null && cell.Type == CellContentType.Content && cell.RowSpan > 1)
                {
                    int spanEnd = cell.RowIndex + cell.RowSpan - 1;
                    if (spanEnd > groupEnd)
                        groupEnd = spanEnd;
                }
            }
            
            return groupEnd;
        }

        private Unit MovePreviousRows(int startRowIndex, int endRowIndex, PDFLayoutRegion oldRegion, PDFLayoutRegion newParent, Unit headOffset)
        {
            //TODO: This needs to ExcludeFromOutput the rows from the old region, and layout the rows in the new region, 
            // and then return the total height of the rows that were moved 
            // so that we can adjust the offsets of the rows in the new region accordingly.
            // To take account of varying column widths.


            Unit offset = 0;
            for (int i = startRowIndex; i < endRowIndex; i++)
            {
                RowReference rowRef = this.AllCells.AllRows[i];
                if (rowRef.Block != null)
                {
                    // Move this row to the new region
                    oldRegion.RemoveItem(rowRef.Block, updateSize: true);
                    newParent.AddExistingItem(rowRef.Block);

                    rowRef.Block.Offset(0, headOffset);
                    offset += rowRef.Block.Height;
                    //rowRef.OwnerGrid = this.AllCells.CurrentGrid; // Update the owner grid reference for the row
                }
            }
            
            return offset;
        }

        /// <summary>
        /// When a row with rowspan cells overflows to a new region,
        /// this method ensures all rows affected by that rowspan move together.
        /// For example, if row 0 has a cell with rowspan=3, and row 0 overflows,
        /// then rows 1 and 2 are also moved to maintain the rowspan group.
        /// </summary>
        /// <param name="rowindex">The index of the row that overflowed</param>
        /// <param name="pageHeaderHeight">Height of repeating header rows on the new page</param>
        private void LayoutAdditionalSpannedRows(int rowindex, Unit pageHeaderHeight)
        {
            // Find the maximum rowspan extent from the cells in this row
            RowReference currentRow = this._tblRef.AllRows[rowindex];
            int maxSpanEnd = rowindex; // At minimum, the current row
            
            // Check all cells in this row to find how far their rowspans extend
            for (int colIndex = 0; colIndex < this.AllCells.TotalColumnCount; colIndex++)
            {
                CellReference cref = currentRow[colIndex];
                if (cref != null && cref.Type == CellContentType.Content && cref.RowSpan > 1)
                {
                    // This cell spans down, so check where it ends
                    int spanEnd = cref.RowIndex + cref.RowSpan - 1;
                    if (spanEnd > maxSpanEnd)
                        maxSpanEnd = spanEnd;
                }
            }
            
            // If there are additional rows affected by the rowspan, layout them too
            if (maxSpanEnd > rowindex)
            {
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, 
                        $"Row {rowindex} has rowspan cells extending to row {maxSpanEnd}. Laying out additional spanned rows.");
                
                // Layout each additional row affected by the rowspan
                Unit additionalOffset = Unit.Zero;
                for (int spanRowIndex = rowindex + 1; spanRowIndex <= maxSpanEnd && spanRowIndex < this.Table.Rows.Count; spanRowIndex++)
                {
                    if (this.ContinueLayout)
                    {
                        TableRow spanRow = this.Table.Rows[spanRowIndex];
                        if (spanRow != null && spanRow.Visible)
                        {
                            Unit spanRowHeight = this.DoLayoutTableRow(spanRow, spanRowIndex, false);
                            additionalOffset += spanRowHeight;
                        }
                    }
                }
                
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory,
                        $"Completed layout of {maxSpanEnd - rowindex} additional spanned rows with total height {additionalOffset}");
            }
        }

        #region private PDFUnit DoLayoutRepeatingRows(ref int rowindex)

        /// <summary>
        /// Lays out the known repeating rows at the top of a new table grid
        /// </summary>
        /// <param name="rowindex">The index of the row where the repeating rows should be laid out</param>
        /// <returns>The total height of the repeating rows</returns>
        private Unit DoLayoutRepeatingRows(int rowindex)
        {
            Unit height = 0;
            if (this.AllCells.HasRepeats)
            {
                if(this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Repeating rows at the top of a new table grid");

                foreach (RowReference rref in this.AllCells.RepeatRows)
                {
                    if (rref.RowIndex < rowindex)
                    {
                        Unit rowHeight = this.DoLayoutTableRow(rref.Row, rref.RowIndex, true);
                        height += rowHeight;
                    }
                }
            }
            return height;
        }

        #endregion

        #region private void DoLayoutRowCells(PDFTableRow row, int rowindex)

        /// <summary>
        /// Lays out the cells in a single row
        /// </summary>
        /// <param name="row">The cells to layout</param>
        /// <param name="rowindex">The index of the row we are laying out</param>
        /// <returns>The maximum height of the row</returns>
        private Unit DoLayoutRowCells(TableRow row, int rowindex, bool repeating)
        {
            Unit offsetX = Unit.Zero;
            int cellcount = _tblRef.AllCells.GetLength(1);
            int cellsprocessed = 0;
            int cellindex = 0;

            while (cellsprocessed < cellcount && cellindex < cellcount)
            {
                _lastRowWasMovedToANewTable = false;
                CellReference cref = _tblRef.AllCells[rowindex, cellindex];

                bool splitting = !repeating && null != _split && _split.Row == row;
                if (splitting)
                    this.BeginSplitRowCell(cellindex); //every cell starts in the first piece of the row

                PDFLayoutRegion cellRegion = this._rowblock.CurrentRegion;

                Unit w = Unit.Zero;
                for (int i = 0; i < cref.ColumnSpan; i++)
                {
                    w += _widths[cellindex + i].Size;
                }
                //set the total bounds for the region, and make the height the 
                Rect total = new Rect(offsetX, cellRegion.TotalBounds.Y, w, cellRegion.TotalBounds.Height);
                cellRegion.TotalBounds = total;
                this._rowblock.CurrentRegion.SetMaxWidth(_widths[cellindex].Size);

                if (cref.Type == CellContentType.Content && cref.Cell.Visible && cref.FullStyle.GetValue(StyleKeys.PositionDisplayKey, DisplayMode.Block) != DisplayMode.Invisible)
                {
                    this.DoLayoutARowCell(cref, cref.Cell, cellindex, rowindex, repeating);
                    if (splitting)
                        this.EndSplitRowCell(cref, cellindex);
                }
                if (_lastRowWasMovedToANewTable) //to remove as not using.
                {
                    GridReference gref = AllCells.CurrentGrid;
                    RowReference currrow = gref[0];
                    PDFLayoutBlock rowBlock = gref.TableBlock.LastOpenBlock();
                    currrow.Block = rowBlock;
                    this._rowblock = rowBlock;
                }

                offsetX += cellRegion.TotalBounds.Width;

                bool forced = true;

                //move on to the next region beyond the column span
                for (int i = 0; i < cref.ColumnSpan; i++)
                {
                    this._rowblock.MoveToNextRegion(forced, Unit.Zero, this.Context);
                }

                cellindex += cref.ColumnSpan;
                cellsprocessed++;
            }

            if (!repeating && null != _split && _split.Row == row)
                return this.EndRowSplit(rowindex);

            Unit maxh = this._tblRef.GetMaxCellHeightForRow(rowindex);
            this._tblRef.SetCellHeightForRow(rowindex, maxh);

            return maxh;
        }

        #endregion

        #region private void DoLayoutARowCell(PDFTableCell cell, int cellindex, int rowindex)

        /// <summary>
        /// Sets up the cell for laying out, with the styles and artefacts before calling 
        /// DoLayoutAcell - that lays out the content of the cell.
        /// </summary>
        /// <param name="cell">The cell to layout the content for</param>
        /// <param name="colindex">The column index of the cell in the row</param>
        /// <param name="rowindex">the index of the row the cell is on.</param>
        private void DoLayoutARowCell(CellReference cref, TableCell cell, int colindex, int rowindex, bool repeating)
        {
            

            Scryber.Styles.Style applied = cref.AppliedStyle;
            if (null != applied)
                this.StyleStack.Push(applied);

            Scryber.Styles.Style full = cref.FullStyle;

            PDFArtefactRegistrationSet artefacts = this.Context.IsMeasuring ? null : cell.RegisterLayoutArtefacts(this.Context, full);

            //Call the base implementation to actually layout the cell.
            this.DoLayoutACell(cref, cell, full, colindex, rowindex, repeating);

            if (null != applied)
                this.StyleStack.Pop();

            //We want to add the child only if it should be rendered and we are a full block
            if (this.ContinueLayout)
                RegisterChildLayout(cell);

            if (null != artefacts)
                cell.CloseLayoutArtefacts(this.Context, artefacts, full);


        }

        #endregion

        #region private void DoLayoutACell(PDFTableCell cell, Styles.PDFStyle full, int colindex, int rowindex)

        /// <summary>
        /// Performs the actual content layout of the cell
        /// </summary>
        /// <param name="cell">The cell to layout</param>
        /// <param name="full">The full style of the cell</param>
        /// <param name="colindex">The index of the column the cell is in</param>
        /// <param name="rowindex">The index of the row the cell is in</param>
        private void DoLayoutACell(CellReference cref, TableCell cell, Styles.Style full, int colindex, int rowindex, bool repeating)
        {
            try
            {
                //Apply the any actual or calculated widths to the cell - the height or width can
                //be applied to other cells in the same row or columm
                if (full.Immutable == false)
                {
                    if (cref.HasExplicitWidth)
                        full.Size.Width = cref.TotalWidth;
                    if (cref.HasExplicitHeight)
                        full.Size.Height = cref.TotalHeight;
                }


                using (IPDFLayoutEngine engine = cell.GetEngine(this, this.Context, full))
                {
                    //In a row that can split, the cell carries on in the next piece rather than clipping
                    //(it has no explicit height, or the row could not split). As in a browser, overflow: hidden
                    //on a cell without a height hides nothing - the cell grows.
                    if (!repeating && null != _split && _split.RowIndex == rowindex && engine is LayoutEngineTableCell cellEngine)
                        cellEngine.ContinuesAcrossRowPieces = true;

                    engine.Layout(this.Context, full);
                }

                PDFLayoutRegion rowregion = this._rowblock.CurrentRegion;


                if (rowregion.Contents.Count > 0)
                {
                    PDFLayoutItem last = rowregion.Contents[rowregion.Contents.Count - 1];
                    if (last is PDFLayoutBlock)
                    {
                        if (repeating)
                        {
                            //TODO: Set a reference to the repeating cell on the current grid
                        }
                        else
                            cref.Block = (PDFLayoutBlock)last;

                    }
                    else if (this.Context.Conformance == ParserConformanceMode.Strict)
                        throw new PDFLayoutException("The last item in the region was not a block. A block should be the last item as we have just laid out a cell");
                    else
                        this.Context.TraceLog.Add(TraceLevel.Failure, TableEngineLogCategory, "The last item in the region was not a block. A block should be the last item as we have just laid out a cell");
                }
            }
            catch (PDFLayoutException)
            {
                throw;
            }
            catch (Exception ex)
            {
                string msg = String.Format(Errors.LayoutFailedForComponent, cell.ID, ex.Message);
                throw new PDFLayoutException(msg, ex);
            }
        }


        #endregion

        //
        // grid calculation and style building
        //

        #region private void BuildStyles(out int rowcount, out int columncount)

        /// <summary>
        /// Builds complete arrays of all the row and cell full styles in the grid, taking account of any spanned cells.
        /// Sets the instance variables _rowfullstyles, _rowappliedstyles and _cellrefs for the style arrays and returns the final row and coulmn count as out (reference) parameters
        /// </summary>
        /// <param name="rowcount">Set to the final row count</param>
        /// <param name="columncount">Set to the final column count</param>
        private void BuildStyles(out int rowcount, out int columncount)
        {
            List<Style> rowfulls = new List<Style>();
            List<List<CellContentReference>> cellrefs = new List<List<CellContentReference>>();

            List<Style> rowapplieds = new List<Style>();
            
            int maxcolcount = 0;
            List<int> rowspanRemaining = new List<int>();

            var tablePos = this.FullStyle.CreatePostionOptions(this.Context.PositionDepth > 0);
            var tableFont = this.FullStyle.CreateTextOptions();

            foreach (TableRow row in this.Table.Rows)
            {
                if (row.Visible == false)
                    continue;

                Style rowapplied = null;
                Style rowfull = null;

                if (!string.IsNullOrEmpty(row.DataStyleIdentifier) && this.Context.DocumentLayout.TryGetStyleWithIdentifier(row.DataStyleIdentifier, out rowapplied, out rowfull))
                {
                    this.StyleStack.Push(rowapplied);
                }
                else
                {
                    this.Context.PerformanceMonitor.Begin(PerformanceMonitorType.Style_Build);
                    //Populate the style stack with the applied row style and build it's full style.
                    rowapplied = row.GetAppliedStyle();

                    this.StyleStack.Push(rowapplied);

                    rowfull = this.BuildRowFullStyle(row, tablePos, tableFont);

                    if (!string.IsNullOrEmpty(row.DataStyleIdentifier))
                        this.Context.DocumentLayout.SetStyleWithIdentifier(row.DataStyleIdentifier, rowapplied, rowfull);

                    this.Context.PerformanceMonitor.End(PerformanceMonitorType.Style_Build);

                }

                //If we are set to invisible then ingnore eveything

                StyleValue<DisplayMode> found;
                if(rowfull.GetValue(StyleKeys.PositionDisplayKey, DisplayMode.Block) == DisplayMode.Invisible)
                {
                    this.StyleStack.Pop();
                    row.Visible = false;
                    continue;
                }

                //A collapsed row is removed from the table (and its space), as with display none.
                if (rowfull.GetValue(StyleKeys.TextVisibilityKey, Visibility.Visible) == Visibility.Collapse)
                {
                    this.StyleStack.Pop();
                    row.Visible = false;
                    continue;
                }

                rowapplieds.Add(rowapplied);
                rowfulls.Add(rowfull);

                var rowPos = rowfull.CreatePostionOptions(this.Context.PositionDepth > 0);
                var rowFont = rowfull.CreateTextOptions();

                //For each of the cells in the row

                List<CellContentReference> rowcellcontents = new List<CellContentReference>();
                cellrefs.Add(rowcellcontents);

                int columnIndex = 0;
                foreach (TableCell cell in row.Cells)
                {
                    if (cell.Visible == false)
                        continue;

                    // Skip columns occupied by a rowspan from previous rows
                    while (columnIndex < rowspanRemaining.Count && rowspanRemaining[columnIndex] > 0)
                    {
                        rowcellcontents.Add(new CellContentReference(null, null, CellContentType.SpannedRow));
                        rowspanRemaining[columnIndex]--;
                        columnIndex++;
                    }

                    Style cellfull = null;
                    Style cellapplied = null;

                    // NOTE: if a DataStyleIdentifier is shared by cells in different columns, the cached
                    // style below (from whichever cell populated it first) is reused as-is, bypassing the
                    // column style lookup for this specific column. This mirrors an existing limitation of
                    // the DataStyleIdentifier cache (it does not vary the cached style by column), not
                    // something newly introduced by column style support.
                    if (!string.IsNullOrEmpty(cell.DataStyleIdentifier) && Context.DocumentLayout.TryGetStyleWithIdentifier(cell.DataStyleIdentifier, out cellapplied, out cellfull))
                    {
                        this.StyleStack.Push(cellapplied);
                    }
                    else
                    {
                        this.Context.PerformanceMonitor.Begin(PerformanceMonitorType.Style_Build);

                        // Find any colgroup/col definition covering this cell's starting column, before
                        // resolving the cell's applied style, so a matched class name can influence
                        // document-level (class-selector) style matching for this cell too.
                        var colStyle = this.GetMatchingColumnStyle(columnIndex);
                        if (colStyle != null && !string.IsNullOrEmpty(colStyle.StyleClass))
                        {
                            var ownClass = cell.OwnStyleClass;
                            cell.StyleClass = string.IsNullOrEmpty(ownClass)
                                ? colStyle.StyleClass
                                : colStyle.StyleClass + " " + ownClass;
                        }

                        cellapplied = cell.GetAppliedStyle();

                        // Mix in the column's own directly-set style values (e.g. bgcolor/width/align set
                        // right on the <col>/<colgroup> element) underneath the cell's already-resolved
                        // applied style: merge the column's style into a blank style first, then merge the
                        // cell's own applied style into the same blank style second, so the cell's own
                        // values (including anything just matched via the class above) always win when
                        // both define the same style value.
                        if (colStyle != null && colStyle.HasStyle)
                        {
                            var blank = new Style();
                            colStyle.Style.MergeInto(blank);

                            // GetMatchingColumnStyle only ever resolves the cell's STARTING column - for a
                            // colspan > 1 cell, that one column's width is not the cell's own rendered
                            // width (the sum of every column it spans, computed separately in
                            // DoLayoutRowCells/_widths and applied directly to the cell's layout region).
                            // Merging it in anyway would narrow the cell's full style to a single column's
                            // share; DoLayoutACell then takes that bogus "explicit width" at face value and
                            // forces the cell's own CONTENT layout to it, even though the cell's outer box
                            // is correctly sized to the full span - the box looks right, but any wrapped
                            // text/nested content inside is squeezed into one column's width. Drop it here
                            // so only a genuine author-set width on the cell/td itself can win.
                            if (cell.CellColumnSpan > 1)
                                blank.RemoveValue(StyleKeys.SizeWidthKey);

                            cellapplied.MergeInto(blank);
                            cellapplied = blank;
                        }

                        this.StyleStack.Push(cellapplied);

                        cellfull = this.BuildCellFullStyle(cell, row, rowfull, tablePos, rowPos, rowFont);

                        if (!string.IsNullOrEmpty(cell.DataStyleIdentifier))
                            Context.DocumentLayout.SetStyleWithIdentifier(cell.DataStyleIdentifier, cellapplied, cellfull);

                        this.Context.PerformanceMonitor.End(PerformanceMonitorType.Style_Build);
                    }

                    //If we are set to invisible then ingnore eveything

                    if (cellfull.TryGetValue(StyleKeys.PositionDisplayKey, out found)
                        && found.Value(cellfull) == DisplayMode.Invisible)
                    {
                        this.StyleStack.Pop();
                        cell.Visible = false;
                        continue;
                    }

                    rowcellcontents.Add(new CellContentReference(cellfull, cellapplied, CellContentType.Content));

                    //If this cell spans more than 1 column then add null to the row cell styles for each spanned column

                    StyleValue<int> spanVal;
                    int span;
                    if (cellfull.TryGetValue(StyleKeys.TableCellColumnSpanKey, out spanVal))
                        span = spanVal.Value(cellfull);
                    else
                        //Deleted the allow changes to set the cellColumnSpan value on the style
                        span = 1;

                    if (span == 0)
                        throw new ArgumentOutOfRangeException("span","Cell column count cannot be less than 1. ");

                    // Get the rowspan for this cell (default 1)
                    StyleValue<int> rowspanVal;
                    int rowspan = 1;
                    if (cellfull.TryGetValue(StyleKeys.TableCellRowSpanKey, out rowspanVal))
                        rowspan = rowspanVal.Value(cellfull);

                    if (rowspan < 1)
                        rowspan = 1;

                    // Ensure rowspan tracking list has enough columns
                    for (int i = rowspanRemaining.Count; i < columnIndex + span; i++)
                        rowspanRemaining.Add(0);

                    // Track rowspan occupancy for subsequent rows
                    if (rowspan > 1)
                    {
                        for (int i = 0; i < span; i++)
                        {
                            int idx = columnIndex + i;
                            rowspanRemaining[idx] = Math.Max(rowspanRemaining[idx], rowspan - 1);
                        }
                    }

                    int remainingSpan = span;
                    while (remainingSpan > 1)
                    {
                        rowcellcontents.Add(new CellContentReference(null, null, CellContentType.SpannedColumn));
                        remainingSpan--;
                    }

                    columnIndex += span;

                    this.StyleStack.Pop();
                }

                // Fill remaining rowspan-occupied columns at end of row
                while (columnIndex < rowspanRemaining.Count)
                {
                    if (rowspanRemaining[columnIndex] > 0)
                    {
                        rowcellcontents.Add(new CellContentReference(null, null, CellContentType.SpannedRow));
                        rowspanRemaining[columnIndex]--;
                    }
                    columnIndex++;
                }

                if (rowcellcontents.Count > maxcolcount)
                    maxcolcount = rowcellcontents.Count;

                this.StyleStack.Pop();
            }

            rowcount = rowfulls.Count;
            columncount = maxcolcount;

            this._rowfullstyles = rowfulls.ToArray();
            this._rowappliedstyles = rowapplieds.ToArray();

            this._cellContents = new CellContentReference[rowfulls.Count, maxcolcount];

            for (int r = 0; r < rowcount; r++)
            {
                List<CellContentReference> rsf = cellrefs[r];

                for (int c = 0; c < maxcolcount; c++)
                {
                    if (c < rsf.Count)
                    {
                        this._cellContents[r, c] = rsf[c];
                    }
                }
            }

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, string.Format("Table grid calculated at {0} rows by {1} columns", rowcount, maxcolcount));
        }

        #endregion

        #region private List<HTMLColBase> GetColumnDefinitions() + private TableCell GetMatchingColumnStyle(int)

        /// <summary>
        /// Scans the table's own direct content (not just its Rows) for colgroup/col definitions, in
        /// document order, assigning each one - and, for a colgroup delegating to child &lt;col&gt;
        /// elements, each of those children too - a ColumnOffset based on a running column counter that
        /// advances by each definition's EffectiveSpan. Built once (lazily) per table layout.
        /// </summary>
        private List<HTMLColBase> GetColumnDefinitions()
        {
            if (!_columnDefinitionsBuilt)
            {
                _columnDefinitions = new List<HTMLColBase>();
                int offset = 0;

                foreach (var child in ((IContainerComponent)this.Table).Content)
                {
                    if (child is HTMLColBase colbase)
                    {
                        colbase.ColumnOffset = offset;

                        if (colbase is HTMLColGroup group && group.Span < 0 && group.HasColumns)
                        {
                            int childOffset = offset;
                            foreach (var col in group.Columns)
                            {
                                col.ColumnOffset = childOffset;
                                childOffset += col.EffectiveSpan;
                            }
                        }

                        offset += colbase.EffectiveSpan;
                        _columnDefinitions.Add(colbase);
                    }
                }

                _columnDefinitionsBuilt = true;
            }

            return _columnDefinitions;
        }

        /// <summary>
        /// Finds the first colgroup/col definition that covers the given column index and returns a
        /// throwaway TableCell holding whatever Style/StyleClass it would apply - reusing
        /// HTMLColBase.ApplyStyleToColumnCell's existing matching and merge logic without mutating the
        /// real cell. Returns null if no definition covers this column.
        /// </summary>
        private TableCell GetMatchingColumnStyle(int columnIndex)
        {
            var defs = this.GetColumnDefinitions();
            if (defs.Count == 0)
                return null;

            foreach (var def in defs)
            {
                var scratch = new TableCell();
                if (def.ApplyStyleToColumnCell(columnIndex, scratch))
                    return scratch;
            }

            return null;
        }

        /// <summary>
        /// Finds the real, still document-attached col/colgroup component covering the given column
        /// index - unlike GetMatchingColumnStyle, which only returns a throwaway scratch copy of its
        /// style values. Needed wherever the column's width (or any other property) must go through the
        /// real style-resolution pipeline (GetAppliedStyle/BuildColumnFullStyle) for correct CSS cascade,
        /// inheritance and variable (calc()/var()) scope, rather than just the flat values
        /// ApplyStyleToColumnCell copies across.
        /// </summary>
        private HTMLColBase GetMatchingColumnComponent(int columnIndex)
        {
            var defs = this.GetColumnDefinitions();
            foreach (var def in defs)
            {
                var found = def.GetMatchingColumnComponent(columnIndex);
                if (found != null)
                    return found;
            }

            return null;
        }

        #endregion

        #region private void AdjustRowspanCellHeights()

        /// <summary>
        /// After all rows have been laid out, adjusts the height of cells with rowspan > 1
        /// to span the full height of all rows they cover.
        /// </summary>
        private void AdjustRowspanCellHeights()
        {
            int rowcount = this._tblRef.AllRows.Length;
            int colcount = this._tblRef.TotalColumnCount;

            // Snapshot natural row heights before adjusting any spanning cell.
            // Without this, an earlier spanning cell (e.g. B rowspan=2) would have its
            // block height raised to 98pt before a later spanning cell (E rowspan=3)
            // computes GetMaxCellHeightForRow(row0), which would then see 98pt for B
            // instead of the natural 44pt — inflating E's combined height incorrectly.
            Unit[] rowHeights = new Unit[rowcount];
            for (int r = 0; r < rowcount; r++)
                rowHeights[r] = this._tblRef.GetMaxCellHeightForRow(r);

            for (int r = 0; r < rowcount; r++)
            {
                for (int c = 0; c < colcount; c++)
                {
                    CellReference cref = this._tblRef.AllCells[r, c];

                    if (cref == null || cref.Block == null || cref.Type != CellContentType.Content || cref.RowSpan <= 1)
                        continue;

                    int rowspan = cref.RowSpan;
                    int lastSpanRow = Math.Min(r + rowspan - 1, rowcount - 1);

                    //If the first row of the group split across pages, the spanning cell runs on from its block
                    //in the last piece, alongside the other rows of the group.
                    PDFLayoutBlock spanBlock = cref.Block;
                    Unit combinedHeight = rowHeights[r];
                    PDFLayoutBlock lastPiece = GetSplitRowLastPiece(r);
                    if (null != lastPiece)
                    {
                        PDFLayoutBlock lastCell = LastBlockIn(lastPiece.Columns[c]);
                        if (null == lastCell)
                            continue;
                        spanBlock = lastCell;
                        combinedHeight = lastPiece.Height;
                    }

                    for (int spanRow = r + 1; spanRow <= lastSpanRow; spanRow++)
                    {
                        combinedHeight += rowHeights[spanRow];

                        //A row of the group that split across pages: the cell runs to the bottom of that row's first
                        //piece, and carries on from its part in the row's last piece
                        PDFLayoutBlock spanned = GetSplitRowLastPiece(spanRow);
                        PDFLayoutBlock part = null != spanned ? GetSpanPart(spanRow, c) : null;
                        if (null != part)
                        {
                            Rect upto = spanBlock.TotalBounds;
                            upto.Height = combinedHeight;
                            spanBlock.TotalBounds = upto;

                            spanBlock = part;
                            combinedHeight = spanned.Height;
                        }
                    }

                    Rect bounds = spanBlock.TotalBounds;
                    bounds.Height = combinedHeight;
                    spanBlock.TotalBounds = bounds;
                }
            }
        }

        #endregion

        #region protected virtual Style BuildRowFullStyle(TableRow row, PDFPositionOptions tablePosition, PDFTextRenderOptions tablefont)


        /// <summary>
        /// Builds the full style for a row, taking into account the table position and font options and the parent component sizer for percentage calculations.
        /// NOTE: The row applied style should be on the style stack before this method is called, so that it can be inherited from when building the full style.
        /// </summary> 
        /// <param name="row">The row to build the style for</param>
        /// <param name="tablePosition">The position options for the table, used for percentage calculations</param>
        /// <param name="tablefont">The font options for the table, used for percentage calculations</param>
        protected virtual Style BuildRowFullStyle(TableRow row, PDFPositionOptions tablePosition, PDFTextRenderOptions tablefont)
        {
            var page = this.DocumentLayout.CurrentPage;
            
            Size pageSize = page.Size.Size;

            Size fontSize = new Size(tablefont.GetZeroCharWidth(), tablefont.GetSize());

            Unit root = Font.DefaultFontSize;

            return this.Context.StyleStack.GetFullStyle(row, pageSize, new ParentComponentSizer(this.GetTableContainerSize), fontSize, root);
        }

        #endregion

        #region protected virtual Style BuildCellFullStyle(TableCell cell, TableRow inrow, Style rowStyle, PDFPositionOptions tablePosition, PDFPositionOptions rowPosition, PDFTextRenderOptions rowfont)

        /// <summary>
        /// Builds the full style for a cell, taking into account the row and table styles and options for percentage calculations. 
        /// NOTE: The cell applied style should be on the style stack before this method is called, so that it can be inherited from when building the full style.
        /// </summary> 
        /// <param name="cell">The cell to build the style for</param>
        /// <param name="inrow">The row the cell is in, used to inherit styles from</param>
        /// <param name="rowStyle">The style of the row, used to inherit styles from</param>
        /// <param name="tablePosition">The position options for the table, used for percentage calculations</param>
        /// <param name="rowPosition">The position options for the row, used for percentage calculations</param>
        /// <param name="rowfont">The font options for the row, used for percentage calculations</param>
        protected virtual Style BuildCellFullStyle(TableCell cell, TableRow inrow, Style rowStyle, PDFPositionOptions tablePosition, PDFPositionOptions rowPosition, PDFTextRenderOptions rowfont)
        {
            var page = this.DocumentLayout.CurrentPage;

            Size pageSize = page.Size.Size;

            Size fontSize = new Size(rowfont.GetZeroCharWidth(), rowfont.GetSize());

            Unit root = Font.DefaultFontSize;

            return this.Context.StyleStack.GetFullStyle(cell, pageSize, new ParentComponentSizer(this.GetTableContainerSize), fontSize, root);
        }

        #endregion

        #region protected virtual Style BuildColumnFullStyle(HTMLColBase col, PDFTextRenderOptions tablefont)

        /// <summary>
        /// Builds the full (flattened) style for a &lt;col&gt;/&lt;colgroup&gt; column definition, using
        /// exactly the same resolution path as BuildRowFullStyle/BuildCellFullStyle - so percentage, em,
        /// rem, viewport units, calc() and var() all resolve the same way they would for any other styled
        /// component, rather than hand-rolling a second, partial implementation of relative-unit handling
        /// for just this one case.
        /// NOTE: The column's own applied style should be on the style stack before this method is
        /// called (see BuildCellFullStyle's identical note), so that it can be inherited from.
        /// </summary>
        /// <param name="col">The real, still document-attached col/colgroup component - not a scratch
        /// copy of its style - so CSS cascade, inheritance and variable scope resolve correctly.</param>
        /// <param name="tablefont">The font options used for em/rem/ex percentage calculations.</param>
        protected virtual Style BuildColumnFullStyle(HTMLColBase col, PDFTextRenderOptions tablefont)
        {
            var page = this.DocumentLayout.CurrentPage;

            Size pageSize = page.Size.Size;

            Size fontSize = new Size(tablefont.GetZeroCharWidth(), tablefont.GetSize());

            Unit root = Font.DefaultFontSize;

            return this.Context.StyleStack.GetFullStyle(col, pageSize, new ParentComponentSizer(this.GetTableContainerSize), fontSize, root);
        }

        #endregion

        #region protected virtual Size GetTableContainerSize(IComponent forComponent, Style withStyle, PositionMode inMode)

        /// <summary> Gets the size of the container for the table, which is used for percentage calculations when building the full styles for the rows and cells. 
        /// By default this returns the available bounds of the current block, but can be overridden to provide a different size if needed (for example if the table is inside a cell and should use the cell size as the container size for percentage calculations).</summary>
        /// <param name="forComponent">The component we are getting the container size for (either a row or a cell)</param>
        /// <param name="withStyle">The full style of the component we are getting the container size for, which can be used to determine the size if needed</param>
        /// <param name="inMode">The position mode we are calculating the size for (for example, if we are calculating the size for a cell, the mode will be PositionMode.Cell, and if we are calculating the size for a row, the mode will be PositionMode.Row)</param>
        protected virtual Size GetTableContainerSize(IComponent forComponent, Style withStyle, PositionMode inMode)
        {
            var block = this.CurrentBlock;
            var tablePos = this.FullStyle.CreatePostionOptions(this.Context.PositionDepth > 0);

            var width = tablePos.Width;
            var height = tablePos.Height;

            
            var w = width.HasValue ? width.Value : block.AvailableBounds.Width;
            var h = height.HasValue ? height.Value : block.AvailableBounds.Height;

            return new Size(w, h);
        }

        #endregion

        #region private void CalculateTableSpace()

        /// <summary>
        /// Calculates the available space in the current block to 
        /// fit the table, and initializes it's region to this.
        /// </summary>
        private Rect CalculateTableSpace(PDFLayoutBlock tableblock, PDFPositionOptions tablepos)
        {
            Rect space = this.CurrentBlock.CurrentRegion.TotalBounds;
            space.Y = this.CurrentBlock.CurrentRegion.Height;
            space.X = 0;
            space.Height -= space.Y;


            if (tablepos.Width.HasValue)
                space.Width = tablepos.Width.Value;
            else if (tablepos.MaximumWidth.HasValue)
                space.Width = tablepos.MaximumWidth.Value + tablepos.Margins.Left + tablepos.Margins.Right;

            if (tablepos.Height.HasValue)
                space.Height = tablepos.Height.Value;
            else if (tablepos.MaximumHeight.HasValue)
                space.Height = tablepos.MaximumHeight.Value + tablepos.Margins.Top + tablepos.Margins.Bottom;

            if (tablepos.Margins.IsEmpty == false)
            {
                //We only account for the margins if we don't have an explicit height
                if (tablepos.Width.HasValue == false)
                    space.Width -= tablepos.Margins.Left + tablepos.Margins.Right;

                if (tablepos.Height.HasValue == false)
                    space.Height -= tablepos.Margins.Top + tablepos.Margins.Bottom;
            }

            PDFColumnOptions columnOptions = new PDFColumnOptions() { AlleyWidth = Unit.Zero, AutoFlow = false, ColumnCount = 1 };
            tableblock.InitRegions(space, tablepos, columnOptions, this.Context);

            if (tablepos.Padding.IsEmpty == false)
            {
                //Don't alter the position for the padding
                space.Width -= tablepos.Padding.Left + tablepos.Padding.Right;
                space.Height -= tablepos.Padding.Top + tablepos.Padding.Bottom;
            }

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, string.Format("Table grid available space is {0}", space.ToString()));


            return space;
        }

        #endregion

        #region protected virtual void PushConsistentSizes()

        /// <summary>
        /// Makes sure all the cells in the same column have the same (maximum) width across all rows.
        /// </summary>
        protected virtual void PushConsistentCellWidths()
        {
            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Starting to push the component sizes");

            Unit[] finalwidths = new Unit[_widths.Length];

            //Set the width of the cells in each column
            Unit tableWidth = Unit.Zero;
            for (int colIndex = 0; colIndex < this.AllCells.TotalColumnCount; colIndex++)
            {
                Unit maxColWidth = _tblRef.GetMaxCellWidthForColumn(colIndex);
                if (_widths[colIndex].Explicit)
                    maxColWidth = _widths[colIndex].Size;
                else if (this.AllCells.CurrentGrid.Position.FillWidth)
                    maxColWidth = Unit.Max(maxColWidth, _widths[colIndex].Size);

                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Max column width for #" + colIndex + " is " + maxColWidth);
                finalwidths[colIndex] = maxColWidth;
            }

            for (int colIndex = 0; colIndex < this.AllCells.TotalColumnCount; colIndex++)
            {
                _tblRef.EnsureSufficientWidthForSpannedCells(colIndex, finalwidths);
            }

            tableWidth = Unit.Zero;
            for (int colIndex = 0; colIndex < finalwidths.Length; colIndex++)
            {
                tableWidth += finalwidths[colIndex];
            }

            //A table with no set width is as wide as its content - and at least as wide as its caption's content
            tableWidth = this.WidenForCaption(finalwidths, tableWidth);

            
            for(int colIndex = 0; colIndex < this.AllCells.TotalColumnCount; colIndex++)
            {
                _tblRef.SetCellWidthForColumn(colIndex, finalwidths);
                _tblRef.SetRowOffsetAndWidthForColumn(colIndex, finalwidths);

            }

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "All cells set to the maximum width of their column.");


            int index = 0;
            int last = this.AllCells.AllGrids.Count - 1;

            foreach (GridReference grid in this.AllCells.AllGrids)
            {
                if (grid.StartRowIndex < 0)
                    //this is a grid that has no rows - automatically flowed onto a new nape
                    continue;

                PDFLayoutBlock tableblock = grid.TableBlock;
                //Assumption: The table block contains only one region that contains all the row blocks
                PDFLayoutRegion tableregion = tableblock.Columns[0];


                if (grid.HasHeaderRows)
                {
                    for (int i = 0; i < grid.HeaderRows.Count; i++)
                    {
                        RowReference header = grid.HeaderRows[i];
                        Rect rowbounds = header.Block.TotalBounds;
                        rowbounds.Width = tableWidth;
                        header.Block.TotalBounds = rowbounds;
                        tableregion.AddToSize(header.Block);
                    }
                }
                for (int rowindex = grid.StartRowIndex; rowindex < grid.EndRowIndex + 1; rowindex++)
                {
                    RowReference rowref = this.AllCells.AllRows[rowindex];
                    PDFLayoutBlock row = grid.GetRowBlock(rowindex);
                    if (null != row)
                    {
                        Rect rowbounds = row.TotalBounds;
                        rowbounds.Width = tableWidth; // +row.Position.Padding.Left + row.Position.Padding.Right + row.Position.Margins.Left + row.Position.Margins.Right;
                        row.TotalBounds = rowbounds;
                        tableregion.AddToSize(row);

                        if (this.Context.ShouldLogDebug)
                            this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Added row index " + rowindex + " to the table grid region " + tableregion.ToString());

                        //for this row set the region size in each of the cells to the matching size of the block.
                        if (row == rowref.Block)
                            this.SetCellRegionSizesOnRow(rowindex, row);
                        else
                            this.SetCellRegionSizesOnPiece(rowindex, row);
                    }
                    else
                        this.Context.TraceLog.Add(TraceLevel.Warning, TableEngineLogCategory, "Table row at index " + rowindex + " in table " + this.Table.ID + " does not have a block associated with it, so cannot push consistent widths");

                }

                if (!tableblock.IsClosed)
                    tableblock.Close();
                tableblock.SetContentSize(tableWidth, tableregion.Height);

                //Should only add the size of the last grid to the current region.
                if (index == last)
                {
                    PDFLayoutBlock parent = tableblock.Parent as PDFLayoutBlock;
                    parent.CurrentRegion.AddToSize(tableblock);
                }

                index++;

            }
            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "All row sizes added to the final table height");
        }

        /// <summary>
        /// For a later piece of a split row: gives each cell block the width of the cell in the first piece,
        /// and sizes its regions to the block, as SetCellRegionSizesOnRow does for the first.
        /// </summary>
        private void SetCellRegionSizesOnPiece(int rowindex, PDFLayoutBlock piece)
        {
            for (int i = 0; i < this.AllCells.TotalColumnCount && i < piece.Columns.Length; i++)
            {
                CellReference cref = this.AllCells.AllCells[rowindex, i];
                PDFLayoutBlock cellblock = LastBlockIn(piece.Columns[i]);
                if (null == cellblock || null == cref || null == cref.Block)
                    continue;

                Rect total = cellblock.TotalBounds;
                total.Width = cref.Block.TotalBounds.Width;
                cellblock.TotalBounds = total;

                PDFLayoutRegion region = cellblock.Columns[0];
                Rect bounds = region.TotalBounds;
                PDFPositionOptions cellpos = cellblock.Position;
                bounds.Width = cellblock.Width - (cellpos.Padding.Left + cellpos.Padding.Right + cellpos.Margins.Left + cellpos.Margins.Right);
                bounds.Height = cellblock.Height - (cellpos.Padding.Top + cellpos.Padding.Bottom + cellpos.Margins.Top + cellpos.Margins.Bottom);
                if (cellblock.ColumnOptions.ColumnCount == 1)
                    region.TotalBounds = bounds;
            }
        }

        private void SetCellRegionSizesOnRow(int rowindex, PDFLayoutBlock rowblock)
        {
            for (int i = 0; i < this.AllCells.TotalColumnCount; i++)
            {
                CellReference cref = this.AllCells.AllCells[rowindex, i];
                if (null != cref && null != cref.Block)
                {
                    PDFLayoutBlock cellblock = cref.Block;
                    PDFLayoutRegion region = cellblock.Columns[0];
                    Rect bounds = region.TotalBounds;
                    PDFPositionOptions cellpos = cellblock.Position;

                    bounds.Width = cellblock.Width - (cellpos.Padding.Left + cellpos.Padding.Right + cellpos.Margins.Left + cellpos.Margins.Right);
                    bounds.Height = cellblock.Height - (cellpos.Padding.Top + cellpos.Padding.Bottom + cellpos.Margins.Top + cellpos.Margins.Bottom);

                    if (cellblock.ColumnOptions.ColumnCount == 1)
                    {
                        region.TotalBounds = bounds;
                    }
                    else if (cellblock.ColumnOptions.ColumnCount > 1)
                    {
                        //remove total alley width
                        bounds.Width -= (cellblock.ColumnOptions.AlleyWidth * (cellblock.ColumnOptions.ColumnCount - 1));
                        //divide by the column count
                        bounds.Width /= cellblock.ColumnOptions.ColumnCount;
                        for (int col = 0; col < cellblock.ColumnOptions.ColumnCount; col++)
                        {
                            region = cellblock.Columns[col];
                            region.TotalBounds = bounds;
                            //move next region bounds on by a column width and an alley
                            bounds.X += bounds.Width + cellblock.ColumnOptions.AlleyWidth;
                        }
                    }
                }
            }
        }

        #endregion

        #region public void PushRepeatingRowHeaderHeight()

        /// <summary>
        /// Makes sure all the overflow header row cells have the same height.
        /// </summary>
        public void PushRepeatingRowHeaderHeight()
        {
            if (this._tblRef.AllGrids.Count > 1)
            {
                foreach (GridReference gref in this._tblRef.AllGrids)
                {
                    if (gref.HasHeaderRows)
                    {
                        foreach (RowReference rref in gref.HeaderRows)
                        {
                            Unit h = rref.ExplicitHeight;
                            PDFLayoutBlock rowblock = rref.Block;

                            for (int col = 0; col < this._tblRef.TotalColumnCount; col++)
                            {
                                PDFLayoutRegion cellregion = rowblock.Columns[col];

                                //check there is content in the column - Fix for luis 06/01/2015
                                if (null != cellregion.Contents && cellregion.Contents.Count > 0)
                                {
                                    PDFLayoutBlock cell = cellregion.Contents[0] as PDFLayoutBlock;
                                    Rect total = cell.TotalBounds;
                                    total.Height = h;
                                    cell.TotalBounds = total;
                                }
                            }
                        }
                    }
                }
            }
        }

        #endregion

        #region private void BuildReferenceGrid()

        /// <summary>
        /// Builds a complete grid of references to all rows and cells within the table inc stlyes
        /// </summary>
        private void BuildReferenceGrid(int rowcount, int columncount, PDFPositionOptions tablepos, Rect availableSpace, PDFLayoutBlock tableblock)
        {
            TableReference tbl = new TableReference(rowcount, columncount, this.FullStyle, tablepos);
            GridReference grid = tbl.CurrentGrid;

            grid.AvailableSpace = availableSpace;
            grid.TableBlock = tableblock;
            int rowIndex = 0;

            foreach(TableRow row in this.Table.Rows)
            {

                if (row.Visible == false) //skip hidden rows
                    continue;

                Style applied = _rowappliedstyles[rowIndex];
                Style full = _rowfullstyles[rowIndex];


                RowReference rref = tbl.AddRowReference(row, grid, applied, full, rowIndex);

                this.BuildReferenceCells(tbl, rref, rowIndex, columncount);
                
                rowIndex++;
            }

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Table grid references generated, inc. all styles");

            this._tblRef = tbl;
        }

        private void BuildReferenceCells(TableReference tbl, RowReference rref, int rowIndex, int columncount)
        {
            int cellindex = 0; //the index of the cell in the table row (to take account of spans it is only increments on actual cells).

            for (int column = 0; column < columncount; column++)
            {
                CellContentReference cref = _cellContents[rowIndex, column];
   

                //Check that we are not an empty or spanned cell
                if (cref.Type == CellContentType.Content)
                {
                    if (cellindex >= rref.Row.Cells.Count)
                        throw new ArgumentNullException("No cell exists at column " + column.ToString() + " in row " + rowIndex);

                    TableCell cell = GetNextVisibleCell(rref.Row, ref cellindex);
                    if (null == cell)
                        return;

                    //If we have a table that is full width we need the cells to be full width too.
                    //watching the immutable options
                    if (tbl.CurrentGrid.Position.FillWidth)
                    {
                        bool appliedImmutable = cref.Applied.Immutable;
                        bool fullImmutable = cref.Full.Immutable;

                        cref.Applied.Immutable = false;
                        cref.Full.Immutable = false;

                        cref.Applied.Size.FullWidth = true;
                        cref.Full.Size.FullWidth = true;

                        cref.Applied.Immutable = appliedImmutable;
                        cref.Full.Immutable = fullImmutable;
                    }

                    tbl.AddCellContentReference(cell, rref, cref.Applied, cref.Full, column);

                    cellindex++;
                }
                else
                {
                    tbl.AddEmptyCellReference(rref, column, cref.Type);
                }
            }
        }

        private TableCell GetNextVisibleCell(TableRow row, ref int cellindex)
        {
            while (cellindex < row.Cells.Count)
            {
                TableCell cell = row.Cells[cellindex];
                if (cell.Visible)
                    return cell;

                cellindex++;
            }

            return null;
        }

        #endregion

        #region private void CalcExplicitSizes(int rowcount, int columncount)

        /// <summary>
        /// Calculates the explicit widths and heights of each of the rows and columns.
        /// Stored in the instance variables _columnWidths, _rowHeights
        /// </summary>
        private void CalcExplicitSizes(int rowcount, int columncount)
        {
            CellDimension[] widths = new CellDimension[columncount];
            CellDimension[] heights = new CellDimension[rowcount];
            List<CellReference> spanned = new List<CellReference>();

           

            for (int v = 0; v < rowcount; v++)
            { 
                for (int h = 0; h < columncount; h++)
                {
                    CellReference cref = _tblRef.AllCells[v, h];
                    if (null != cref && cref.Type == CellContentType.Content)
                    {
                        if (cref.ColumnSpan > 1)
                        {
                            if(cref.HasExplicitWidth)
                                spanned.Add(cref);
                        }
                        else
                        {
                            if (cref.HasExplicitWidth)
                            {
                                widths[h].Size = Unit.Max(widths[h].Size, cref.TotalWidth);
                                widths[h].Explicit = true;
                            }
                        }

                        if (cref.HasExplicitHeight)
                        {
                            heights[v].Size = Unit.Max(heights[v].Size, cref.TotalHeight);
                            heights[v].Explicit = true;
                        }
                    }
                }

                RowReference rowref = _tblRef.AllRows[v];

                if (rowref.HasExplicitHeight)
                {
                    heights[v].Size = Unit.Max(heights[v].Size, rowref.ExplicitHeight);
                    heights[v].Explicit = true;
                }

                //We have an explicit height - so lets push this onto all the cells in the row.
                if (heights[v].Explicit)
                {
                    Unit maxh = heights[v].Size;
                    for (int h = 0; h < columncount; h++)
                    {
                        CellReference cref = _tblRef.AllCells[v, h];
                        cref.TotalHeight = maxh;
                    }
                }
            }

            // A column that is never covered by a standalone (ColumnSpan == 1) content cell - e.g. because
            // every row's cell crossing it is part of a colspan - never has its width captured by the loop
            // above, even when a <col>/<colgroup> explicitly defines one: GetMaxCellWidthForColumn (used
            // later by PushConsistentCellWidths as the non-explicit fallback) only measures actual
            // single-column content cells too, so such a column collapses to zero width, and every colspan
            // cell crossing it silently loses that column's contribution. Fall back to the matching column
            // definition's own width for any column still unresolved at this point.
            //
            // Resolved via the real style-resolution pipeline (GetAppliedStyle + BuildColumnFullStyle,
            // exactly as BuildRowFullStyle/BuildCellFullStyle do for a row/cell) rather than hand-rolling
            // relative-unit handling here - this gets percent/em/rem/viewport units, calc() and var() all
            // resolved the same way they would be for any other styled component, for free. It reads the
            // real, still document-attached <col> component (GetMatchingColumnComponent), not the scratch
            // copy GetMatchingColumnStyle returns - GetFullStyle needs the component on the live style
            // stack to inherit from, and a disconnected scratch component has no ancestor chain or
            // variable scope for var() to resolve against.
            if (columncount > 0)
            {
                var tableFontOptions = this.FullStyle.CreateTextOptions();

                for (int h = 0; h < columncount; h++)
                {
                    if (widths[h].Explicit)
                        continue;

                    HTMLColBase colComponent = this.GetMatchingColumnComponent(h);
                    if (null == colComponent)
                        continue;

                    Style colApplied = colComponent.GetAppliedStyle();
                    this.StyleStack.Push(colApplied);
                    Style colFull = this.BuildColumnFullStyle(colComponent, tableFontOptions);
                    this.StyleStack.Pop();

                    var colPos = colFull.CreatePostionOptions(this.Context.PositionDepth > 0);
                    if (colPos.Width.HasValue && colPos.Width.Value > Unit.Zero)
                    {
                        widths[h].Size = colPos.Width.Value;
                        widths[h].Explicit = true;
                    }
                }
            }

            // now take account of the spanned cells to see if we calculate the explicit widths across multiple columns.
            ApplySpannedWidths(widths, spanned);

            _widths = widths;
            _heights = heights;

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "All explicit cell sizes accounted for");
        }

        /// <summary>
        /// Takes all the spanned cells and trys to infer an actual width
        /// </summary>
        /// <param name="widths"></param>
        /// <param name="spanned"></param>
        private void ApplySpannedWidths(CellDimension[] widths, List<CellReference> spanned)
        {
            int resolved = 0; //Number of cell reference widths that were resolved in each run. 
                              //When we hit zero after as run we can infer no more, so need to just split across.

            int currColSpanCount = 2; //The  col-span being actioned in the loop below.
            int spanIndex = 0; //The spanned cell being processed.

            do
            {
                resolved = 0;
                List<CellReference> remaining = new List<CellReference>();

                while (spanned.Count > 0)
                {
                    CellReference cref = spanned[spanIndex];
                    if (cref.ColumnSpan == currColSpanCount)
                    {
                        if (cref.HasExplicitWidth)
                        {
                            if (!AppyJustOneMissingWidth(cref, widths))
                            {
                                //Could not resolve the missing width
                                //Need to loop again before can resolve
                                remaining.Add(cref);
                            }
                            else
                                resolved++;
                        }
                        spanned.RemoveAt(spanIndex);

                        // The removal shifts everything after spanIndex down by one, so if
                        // spanIndex was pointing at the last item, it is now one past the end.
                        if (spanIndex >= spanned.Count)
                            spanIndex = 0;
                    }
                    else
                    {
                        spanIndex++;

                        if (spanIndex >= spanned.Count)
                        {
                            //We have processed all with the current col-span count. Start again with the next col-span
                            spanIndex = 0;
                            currColSpanCount++;
                        }
                    }
                }
                spanned = remaining; //switch 
                currColSpanCount = 2; //reset the col span back to 2

            } while (resolved > 0); // we weren't able to infer any more explicit column widths

            if (spanned.Count > 0)
            {
                //We have some that span more than one indeterminate column.
                this.ApplyMoreThanOneMissingWidth(spanned, widths);
                
            }
        }

        private void ApplyMoreThanOneMissingWidth(List<CellReference> spanned, CellDimension[] widths)
        {
            CellDimension[] newwidths = new CellDimension[widths.Length];
            widths.CopyTo(newwidths, 0);

            foreach (CellReference cref in spanned)
            {
                Unit explicitTotal = Unit.Zero;
                int loosecount = 0;
                List<int> looseindexes = new List<int>();

                for (int i = 0; i < cref.ColumnSpan; i++)
                {
                    int col = cref.ColumnIndex + i;
                    if (widths[col].Explicit)
                    {
                        explicitTotal += widths[col].Size;
                    }
                    else
                    {
                        loosecount++;
                        looseindexes.Add(col);
                    }
                }

                if (loosecount > 0)
                {
                    Unit remainder = cref.TotalWidth - explicitTotal;
                    remainder = remainder / loosecount;
                    foreach (int col in looseindexes)
                    {
                        if (newwidths[col].Size < remainder || newwidths[col].Explicit == false)
                        {
                            newwidths[col].Size = remainder;
                            newwidths[col].Explicit = true;
                        }
                        else
                        {
                            loosecount--; //this column has already been asigned a higher vaule by another cell
                                          //so reduce the count, and recalculate the remainder.
                            if (loosecount > 0)
                            {
                                remainder = cref.TotalWidth - explicitTotal - newwidths[col].Size;
                                remainder = remainder / loosecount;
                            }
                            else //no more loose columns
                                break;
                        }
                    }
                }

                //TODO: There is a posibility that this expands the table too wide for more than one multispanning cell.
                //      Should really calculate the width again.

                
            }
            //copy the values back across
            newwidths.CopyTo(widths, 0);
        }

        private bool AppyJustOneMissingWidth(CellReference cref, CellDimension[] widths)
        {
            Unit explicitTotal = Unit.Zero;
            int loosecount = 0;
            int looseindex = -1;

            for (int i = 0; i < cref.ColumnSpan; i++)
            {
                int col = cref.ColumnIndex + i;
                if (widths[col].Explicit)
                {
                    explicitTotal += widths[col].Size;
                }
                else
                {
                    loosecount++;
                    looseindex = col;
                }
            }

            if (loosecount == 1)
            {
                Unit remainder = cref.TotalWidth - explicitTotal;
                widths[looseindex].Size = remainder;
                widths[looseindex].Explicit = true;
                return true;
            }
            else
                return false;
        }

        #endregion

        #region  private void CalculateUnassignedWidths()

        /// <summary>
        /// Based on the available space left after each explicit width. 
        /// This calculates the remaining available for each column and splits it up between them.  
        /// </summary>
        private void CalculateUnassignedWidths()
        {

            Unit tablewidth;
            Unit totalexplicit = Unit.Zero;

            tablewidth = this.AllCells.CurrentGrid.AvailableSpace.Width;

            int nonExplicitCount = 0;
            for (int i = 0; i < this.AllCells.TotalColumnCount; i++)
            {
                CellDimension w = _widths[i];
                if (w.Explicit == false)
                {
                    nonExplicitCount++;
                }
                else
                {
                    tablewidth -= w.Size;
                    totalexplicit += w.Size;
                }
            }

            if (this.Context.ShouldLogDebug)
                this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Available width for non explicit sizes is " + tablewidth.ToString());

            //make sure we actually have some widths
            if (nonExplicitCount > 0)
            {
                Unit unassignedwidth = tablewidth / nonExplicitCount;
                for (int i = 0; i < _widths.Length; i++)
                {
                    if (_widths[i].Explicit == false)
                        _widths[i].Size = unassignedwidth;
                }

                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Avialable width split between " + nonExplicitCount + " columns, with each given " + unassignedwidth);
            }


        }

        #endregion

        //
        // overflow methods
        //

        #region protected static bool HasAvoidAncestorThatWouldMove(PDFLayoutBlock tableBlock)

        /// <summary>
        /// Returns true if a block the table is inside should not be split (break-inside: avoid) and is not at the top
        /// of its page or column - so moving to the next page would move that block, and the table with it, whole,
        /// rather than split the table. Mirrors the walk in LayoutEngineBase.MoveToNextRegion.
        /// </summary>
        protected static bool HasAvoidAncestorThatWouldMove(PDFLayoutBlock tableBlock)
        {
            var parent = tableBlock.Parent as PDFLayoutBlock;
            while (null != parent && !(parent.Parent is PDFLayoutPage))
            {
                if (null != parent.Columns && parent.Columns.Length > 1 && null != parent.ColumnOptions && parent.ColumnOptions.AutoFlow)
                    return false; //a column can be moved to before any block is (not the cells of a table row)
                if (parent.Position.Height.HasValue || parent.Position.MaximumHeight.HasValue)
                    return false; //a fixed height stops the overflow
                if (parent.OverflowSplit == OverflowSplit.Never)
                    return !IsFirstInItsPageOrColumn(parent);
                parent = parent.Parent as PDFLayoutBlock;
            }
            return false;
        }

        #endregion

        #region protected virtual bool CanSplitTable()

        /// <summary>
        /// Set when a table that should not split (break-inside: avoid) has moved once and is still taller
        /// than the space, so it now splits between rows like any other table.
        /// </summary>
        private bool _splitDespiteAvoid = false;

        protected virtual bool CanSplitTable()
        {
            if (this._splitDespiteAvoid)
                return true;
            else if (this.AllCells.CurrentGrid.Position.OverflowSplit == OverflowSplit.Never)
                return false;
            else if (this.IsInNotSplittingBlock)
                return false;
            else
                return true;
        }

        #endregion

        #region protected virtual void CloseTableAndReleaseRowsFrom(int rowindex)

        /// <summary>
        /// Closes the tabe reference and removes all rows after and including the specified index
        /// </summary>
        /// <param name="rowindex"></param>
        protected virtual void CloseTableAndReleaseRowsFrom(int rowindex)
        {
            if (this.Context.ShouldLogVerbose)
                this.Context.TraceLog.Add(TraceLevel.Verbose, TableEngineLogCategory, "Closing table and releasing all rows after '" + rowindex + "'");

            this._tblRef.SetRowCount(rowindex, true);
        }

        #endregion

        #region protected virtual bool MoveFullTableToNextRegion()

        //Check to see if we have moved the full table to a new region previously
        //if we have, then it means we cannot fit the entire table in one block - so we should truncate.
        private bool _didmovefulltable = false;

        protected virtual bool MoveFullTableToNextRegion()
        {
            if (_didmovefulltable)
            {
                if (this.Context.ShouldLogVerbose)
                    this.Context.TraceLog.Add(TraceLevel.Verbose, TableEngineLogCategory, "Already moved table to the next region so cannot move table '" + this.Table.ID + "' to the next region");

                return false;
            }

            GridReference origGrid = this.AllCells.CurrentGrid;
            PDFLayoutBlock block = origGrid.TableBlock;
            PDFLayoutRegion region = origGrid.TableBlock.CurrentRegion;
            bool newPage;
            if (this.MoveToNextRegion(block.Height, ref region, ref block, out newPage))
            {
                if (this.Context.ShouldLogVerbose)
                    this.Context.TraceLog.Add(TraceLevel.Verbose, TableEngineLogCategory, "Moved entire table '" + this.Table.ID + "' to the next " + (newPage?"Page":"Region") + " and table block is now '" + block.ToString() + "'");

                //If we have a new block then we set the old one as invisible
                if (block != origGrid.TableBlock)
                {
                    origGrid.TableBlock.ExcludeFromOutput = true;
                }

                origGrid.TableBlock = block;
                _didmovefulltable = true;
                return true;
            }
            else
                return false;
        }

        #endregion

        #region protected virtual bool StartNewTableInAnotherRegion(PDFLayoutBlock row, int rowindex)

        /// <summary>
        /// Called when we have run out of available space in the current region to contine 
        /// </summary>
        /// <param name="row"></param>
        /// <param name="rowindex"></param>
        /// <returns></returns>
        protected virtual bool StartNewTableInAnotherRegion(PDFLayoutBlock row, int rowindex)
        {
            GridReference origGrid = this.AllCells.CurrentGrid;

            origGrid.EndRowIndex = rowindex - 1;
            Size origGridSize = origGrid.CalculateContentSize();

            PDFLayoutBlock origTblblock = origGrid.TableBlock;
            if (origTblblock.IsClosed == false)
                origTblblock.Close();
            origTblblock.SetContentSize(origGridSize.Width, origGridSize.Height);


            PDFLayoutRegion origTblRegion = origTblblock.CurrentRegion;
            PDFLayoutRegion tblparent = (origTblblock.Parent as PDFLayoutBlock).CurrentRegion;
            //tblparent.AddToSize(origTblblock);
            this._rowIndex = rowindex;
            PDFLayoutRegion region = row.CurrentRegion;
            bool newpage;

            bool started = this.MoveToNextRegion(row.Height, ref region, ref row, out newpage);
            if (started)
            {
                if (this.Context.ShouldLogVerbose)
                    this.Context.TraceLog.Add(TraceLevel.Verbose, TableEngineLogCategory, "Started table '" + this.Table.ID + "' in a new " + (newpage ? "Page" : "Region") + " and table row block is now '" + row.ToString() + "'");
                
                PDFLayoutBlock newTableBlock = this.AllCells.CurrentGrid.TableBlock;
                PDFLayoutRegion newTableRegion = newTableBlock.CurrentRegion;
                newTableRegion.UsedSize = Size.Empty;

                if (newpage) //need to go back to the top
                    row.Offset(0, _rowOffset);// _rowOffset - row.Height);

                if (origGrid.EndRowIndex < 0)
                {
                    origGrid.TableBlock.ExcludeFromOutput = true;
                }
            }
            return started;

        }

        #endregion

        #region public override PDFLayoutBlock CloseCurrentBlockAndStartNewInRegion(PDFLayoutBlock blockToClose, PDFLayoutRegion joinToRegion)


        bool _lastRowWasMovedToANewTable = false;

        /// <summary>
        /// Overrides the default behaviour to beging a new GridReference to hold the next rows.
        /// </summary>
        /// <param name="blockToClose"></param>
        /// <param name="joinToRegion"></param>
        /// <returns></returns>
        public override PDFLayoutBlock CloseCurrentBlockAndStartNewInRegion(PDFLayoutBlock blockToClose, PDFLayoutRegion joinToRegion)
        {

            PDFLayoutBlock orig = this.CurrentBlock;
            GridReference curr = this.AllCells.CurrentGrid;
            Rect avail = curr.AvailableSpace;
            avail.Height = joinToRegion.AvailableHeight;

            //TODO: Use this to caclulate the space
            PDFLayoutBlock newTable = base.CloseCurrentBlockAndStartNewInRegion(blockToClose, joinToRegion);

            this.CurrentBlock = (PDFLayoutBlock)newTable.Parent;

            GridReference nextgrid = this.AllCells.BeginNewGrid(curr.TableStyle, curr.Position, this._rowIndex);

            nextgrid.TableBlock = newTable;
            if (this._splitDespiteAvoid)
                newTable.OverflowSplit = OverflowSplit.Any;
            avail.Y = 0;

            

            if (nextgrid.Position.Margins.IsEmpty == false)
            {
                Thickness margins = nextgrid.Position.Margins;
                avail.Width -= margins.Left + margins.Right;
                avail.Height -= margins.Top + margins.Right;
                avail.X += margins.Left;
                avail.Y += margins.Top;

            }
            if (nextgrid.Position.Padding.IsEmpty == false)
            {
                Thickness padding = nextgrid.Position.Padding;
                avail.Width -= padding.Left + padding.Right;
                avail.Height -= padding.Top + padding.Bottom;
                avail.X += padding.Left;
                avail.Y += padding.Top;
            }
            nextgrid.AvailableSpace = avail;

            
            this._rowOffset = 0;

            //this._lastRowWasMovedToANewTable = true;

            return newTable;
        }

        #endregion

        // -----------------------------------------------------------------------
        // Shared by LayoutEngineCSSTable and LayoutEngineFlexGrid - both wrap loose
        // content into a TableCell-derived container (AnonymousCell / GridCell
        // respectively) as that content's sole contents. A display:inline-block child
        // - authored instead of the correct display:table-cell for a CSS table, or
        // simply as an ordinary grid item's own display value - currently renders with
        // its content missing once placed as the sole content of a TableCell-derived
        // container. Being the ONLY content there, inline vs block makes no visual
        // difference, so rather than leave it silently blank we're lenient and flip it
        // to block, which those containers render correctly.
        //
        // GetAppliedStyle() lazily computes and caches its result (Component.
        // _appliedStyle) - setting the component's own local .Style property after
        // that cache is already populated (as it will be by the time either engine's
        // synthetic-structure building runs, well after the earlier Style Resolution
        // pipeline stage) has no effect on what later reads of GetAppliedStyle()
        // return. So instead of setting comp.Style, this overrides the display value
        // directly on the SAME cached Style instance the caller already retrieved via
        // GetAppliedStyle().
        //
        // StyleBase.SetValue(key, value) itself does NOT invalidate StyleFull's own
        // secondary caches (_pos/_text/_pgsize/_borders, populated the first time
        // something calls DoCreatePositionOptions/DoCreateTextOptions/etc. on this
        // exact instance) - it only mutates/adds the raw StyleValue entry. If position
        // options for this component had already been requested by anything earlier in
        // the pipeline (a width/measurement pre-pass, for instance), a stale
        // PDFPositionOptions with the old InlineBlock-derived DisplayMode would
        // otherwise survive this override untouched. StyleFull.ClearFullRefs() is the
        // public reset for exactly those caches, so it's called unconditionally after
        // the raw value is set - a no-op if nothing had cached yet (confirmed the
        // common case: Component.GetAppliedStyle() normally returns a plain,
        // uncached Style, not a StyleFull - StyleFull is built later, by the
        // StyleStack, during actual layout), but correctness-critical if something had.
        protected static void NormalizeLooseInlineBlockDisplay(Style appliedStyle, DisplayMode display)
        {
            if (display == DisplayMode.InlineBlock)
            {
                appliedStyle.SetValue(StyleKeys.PositionDisplayKey, DisplayMode.Block);
                (appliedStyle as StyleFull)?.ClearFullRefs();
            }
        }

    }
}
