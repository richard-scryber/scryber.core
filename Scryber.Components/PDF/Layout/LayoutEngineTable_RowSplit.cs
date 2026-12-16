using System;
using System.Collections.Generic;
using System.Linq;
using Scryber.Components;
using Scryber.Drawing;
using Scryber.Styles;

namespace Scryber.PDF.Layout
{
    /// <summary>
    /// Splitting a table row across pages (Plans/TableRowSplit.md, phase 3).
    /// </summary>
    /// <remarks>
    /// <para>A row that can split is laid out in pieces: the first piece takes the space left on the page,
    /// and each following piece is a new row block at the top of the next grid (page or column), below the repeated
    /// header rows. Each cell starts in the first piece. When its content overflows, the overflow reaches the row piece
    /// (LayoutEngineBase.MoveToNextRegion calls TryContinueInNextPiece), and the cell carries on in the same column of
    /// the next piece, created if it does not exist yet. The next cell then goes back to the first piece - re-entering its
    /// page (PDFLayoutDocument.ReEnter) if that page has been closed - and does the same.</para>
    /// <para>Rules (Plans/TableRowSplit.md): a row kept together (break-inside: avoid, the default) moves to a fresh page
    /// once, whole, and splits only if it is still too tall, or if it is already at the top of the page (R2, R3, R3a).
    /// A row with break-inside: auto splits where it is, once a cell has some content in the first piece (A1, A2).</para>
    /// </remarks>
    public partial class LayoutEngineTable
    {
        /// <summary>
        /// The state of a row being laid out in pieces.
        /// </summary>
        private sealed class RowSplitState
        {
            public int RowIndex;
            public TableRow Row;
            public Style RowStyle;
            public PDFPositionOptions RowPosition;

            /// <summary>True for break-inside: auto - the row splits where it is, rather than moving first.</summary>
            public bool AllowSplitInPlace;

            /// <summary>The styles as they were before the row's own style was pushed, for laying out header rows.</summary>
            public StyleStack TableLevelStyles;

            /// <summary>The row blocks, one for each page (or column) the row is on.</summary>
            public readonly List<PDFLayoutBlock> Pieces = new List<PDFLayoutBlock>();

            /// <summary>The height each piece was given when it was opened.</summary>
            public readonly List<Unit> PieceHeights = new List<Unit>();

            /// <summary>The piece content is being laid out in.</summary>
            public int PieceIndex;

            /// <summary>The column of the cell being laid out.</summary>
            public int Column;

            /// <summary>True once the row has been moved, whole, to a fresh page.</summary>
            public bool MovedWhole;

            /// <summary>The re-entry of an earlier page, while a cell is laid out in a piece there.</summary>
            public PDFLayoutReEntry ReEntry;

            /// <summary>Guards against the hook running while it moves the row itself.</summary>
            public bool InHook;

            /// <summary>Set once some content would not fit even an empty piece: the row is clipped (and reported) from then on.</summary>
            public bool Clipped;

            public bool IsSplit { get { return this.Pieces.Count > 1; } }
        }

        private RowSplitState _split;

        /// <summary>
        /// The last piece of each row that was split, by row index - for the spanning cells of a rowspan group,
        /// which run on from the last piece of the group's first row, alongside the group's other rows.
        /// </summary>
        private Dictionary<int, PDFLayoutBlock> _splitRowLastPieces;

        /// <summary>
        /// Returns the last piece of the row at the index, if it was split across pages, or null.
        /// </summary>
        private PDFLayoutBlock GetSplitRowLastPiece(int rowIndex)
        {
            return null != _splitRowLastPieces && _splitRowLastPieces.TryGetValue(rowIndex, out PDFLayoutBlock piece) ? piece : null;
        }

        /// <summary>
        /// Returns true if the row splits where it is when it does not fit (break-inside: auto), rather than moving
        /// whole to a fresh page first. A &lt;tr&gt; reads its own style; CSS tables and grids read their row div or items.
        /// </summary>
        protected virtual bool RowAllowsSplitInPlace(TableRow row, Style rowStyle)
        {
            return rowStyle.GetValue(StyleKeys.OverflowSplitKey, OverflowSplit.Any) == OverflowSplit.Any;
        }

        /// <summary>
        /// True if the style sets break-inside (or page-break-inside) to auto itself, rather than leaving it unset.
        /// </summary>
        protected static bool IsExplicitlyAuto(Style style)
        {
            return null != style && style.TryGetValue(StyleKeys.OverflowSplitKey, out StyleValue<OverflowSplit> split)
                   && split.Value(style) == OverflowSplit.Any;
        }

        /// <summary>
        /// True if this engine can split its rows across pages. CSS tables and grids keep their rows together for now (phase 4).
        /// </summary>
        protected virtual bool SupportsRowSplit
        {
            get { return true; }
        }

        /// <summary>
        /// Returns true if the row at the index can be laid out in pieces. Header rows, measuring, rows with an explicit
        /// height, rows in a rowspan group, tables that clip, and tables that should not split (or are inside a block that
        /// should not) are laid out as before.
        /// </summary>
        private bool CanSplitRow(int index, bool repeating, PDFLayoutBlock tableblock)
        {
            string reason = null;
            if (repeating || this.Context.IsMeasuring || !this.SupportsRowSplit)
                return false;
            else if (null != _split)
                return false; //a row is already being split - a nested call (header rows)
            else if (_heights[index].Explicit)
                reason = "it has an explicit height";
            else if (this.AllCells.CurrentGrid.Position.OverflowAction == OverflowAction.Clip)
                reason = "the table clips its content";
            else if (!this.CanSplitTable() && !(_didmovefulltable || IsFirstInItsPageOrColumn(tableblock)))
                reason = "the table should not split"; //it moves whole first (once); after that its rows split

            if (null != reason)
            {
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Row " + (index + 1) + " of " + DescribeComponent(this.CounterComponent) + " is kept together, as " + reason);
                return false;
            }
            return true;
        }

        /// <summary>
        /// Begins the split state for a row whose first piece has just been created.
        /// </summary>
        private void BeginRowSplitState(TableRow row, int index, Style rowStyle, PDFPositionOptions rowpos, StyleStack tableLevelStyles, PDFLayoutBlock firstPiece, Unit height)
        {
            var split = new RowSplitState()
            {
                RowIndex = index,
                Row = row,
                RowStyle = rowStyle,
                RowPosition = rowpos,
                AllowSplitInPlace = this.RowAllowsSplitInPlace(row, rowStyle),
                TableLevelStyles = tableLevelStyles
            };
            split.Pieces.Add(firstPiece);
            split.PieceHeights.Add(height);
            _split = split;
        }

        /// <summary>
        /// Called before each cell of a row that may split: the cell starts in the first piece, in its own column.
        /// </summary>
        private void BeginSplitRowCell(int column)
        {
            var split = _split;
            split.Column = column;
            if (split.PieceIndex != 0 || split.ReEntry != null)
            {
                EndSplitReEntry(split);
                PDFLayoutBlock first = split.Pieces[0];
                if (first.IsClosed)
                    split.ReEntry = this.DocumentLayout.ReEnter(first);
                split.PieceIndex = 0;
                this._rowblock = first;
            }
            this._rowblock.SetCurrentColumn(column);
        }

        /// <summary>
        /// Called after each cell of a row that may split. The cell's reference is kept to its block in the first piece.
        /// </summary>
        private void EndSplitRowCell(CellReference cref, int column)
        {
            var split = _split;
            if (!split.IsSplit)
                return;

            PDFLayoutBlock firstCell = LastBlockIn(split.Pieces[0].Columns[column]);
            if (null != firstCell)
                cref.Block = firstCell;
        }

        /// <summary>
        /// Called once all the cells of a row that may split are laid out. Returns to the last page,
        /// makes the last piece the current row block, and sizes the pieces. Returns the height of the last piece.
        /// </summary>
        private Unit EndRowSplit(int rowindex)
        {
            var split = _split;
            EndSplitReEntry(split);

            int last = split.Pieces.Count - 1;
            this._rowblock = split.Pieces[last];
            split.PieceIndex = last;

            if (!split.IsSplit)
            {
                Unit maxh = this._tblRef.GetMaxCellHeightForRow(rowindex);
                this._tblRef.SetCellHeightForRow(rowindex, maxh);
                return maxh;
            }

            //A cell that ended in an earlier piece still has a (empty) part in each later piece, with its borders and background.
            for (int i = 1; i < split.Pieces.Count; i++)
                this.AddEmptyCellParts(split, rowindex, split.Pieces[i]);

            //Every piece but the last fills the space it was given, to the bottom of its page.
            //The last is as tall as its tallest cell. Each cell in a piece is the height of the piece.
            Unit lastHeight = Unit.Zero;
            for (int i = 0; i < split.Pieces.Count; i++)
            {
                PDFLayoutBlock piece = split.Pieces[i];
                Unit h;
                if (i < last)
                    h = split.PieceHeights[i];
                else
                {
                    h = Unit.Zero;
                    foreach (PDFLayoutRegion col in piece.Columns)
                    {
                        PDFLayoutBlock cell = LastBlockIn(col);
                        if (null != cell)
                            h = Unit.Max(h, cell.Height);
                    }
                    lastHeight = h;
                }

                foreach (PDFLayoutRegion col in piece.Columns)
                {
                    PDFLayoutBlock cell = LastBlockIn(col);
                    if (null != cell)
                    {
                        Rect total = cell.TotalBounds;
                        total.Height = h;
                        cell.TotalBounds = total;
                    }
                }

                if (piece.IsClosed)
                {
                    Rect total = piece.TotalBounds;
                    total.Height = h;
                    piece.TotalBounds = total;
                    piece.Size = total.Size;
                }
            }

            this._tblRef.AllRows[rowindex].ExplicitHeight = split.PieceHeights[0];

            if (null == _splitRowLastPieces)
                _splitRowLastPieces = new Dictionary<int, PDFLayoutBlock>();
            _splitRowLastPieces[rowindex] = split.Pieces[last];

            return lastHeight;
        }

        /// <summary>
        /// Adds an empty block for each cell that has no content in this piece of the row, so its borders and background
        /// carry on down the piece, as in a browser. The piece's page is re-entered if it has been closed.
        /// </summary>
        private void AddEmptyCellParts(RowSplitState split, int rowindex, PDFLayoutBlock piece)
        {
            List<int> missing = null;
            for (int col = 0; col < this.AllCells.TotalColumnCount && col < piece.Columns.Length; col++)
            {
                CellReference cref = this.GetCellOrSpanningCell(rowindex, col);
                if (null == cref || cref.Type != CellContentType.Content || null == cref.Cell || !cref.Cell.Visible)
                    continue;
                if (cref.FullStyle.GetValue(StyleKeys.PositionDisplayKey, DisplayMode.Block) == DisplayMode.Invisible)
                    continue;
                if (null != LastBlockIn(piece.Columns[col]))
                    continue;

                if (null == missing)
                    missing = new List<int>();
                missing.Add(col);
            }

            if (null == missing)
                return;

            PDFLayoutReEntry reentry = piece.IsClosed ? this.DocumentLayout.ReEnter(piece) : null;
            try
            {
                foreach (int col in missing)
                {
                    CellReference cref = this.GetCellOrSpanningCell(rowindex, col);
                    piece.SetCurrentColumn(col);
                    CopyColumnBounds(split.Pieces[0], piece, col);
                    PDFLayoutRegion region = piece.Columns[col];

                    PDFPositionOptions pos = cref.FullStyle.CreatePostionOptions(this.Context.PositionDepth > 0).Clone();
                    PDFLayoutBlock empty = piece.BeginNewContainerBlock(cref.Cell, this, cref.FullStyle, DisplayMode.Block);
                    Rect total = new Rect(Unit.Zero, Unit.Zero, region.TotalBounds.Width, Unit.Zero);
                    empty.InitRegions(total, pos, cref.FullStyle.CreateColumnOptions(), this.Context);
                    empty.BlockRepeatIndex = split.Pieces.IndexOf(piece);
                    empty.Close();
                    region.AddToSize(empty);

                    //The part of a cell spanning down from a row above, in the last piece, runs on beside the rows below
                    if (this.AllCells.AllCells[rowindex, col]?.Type == CellContentType.SpannedRow && piece == split.Pieces[split.Pieces.Count - 1])
                    {
                        if (null == _spanParts)
                            _spanParts = new Dictionary<(int, int), PDFLayoutBlock>();
                        _spanParts[(rowindex, col)] = empty;
                    }
                }
            }
            finally
            {
                if (null != reentry)
                    reentry.Return();
            }
        }

        /// <summary>
        /// The part, in the last piece of a split row, of a cell that spans down into that row from above - by row and column.
        /// </summary>
        private Dictionary<(int, int), PDFLayoutBlock> _spanParts;

        private PDFLayoutBlock GetSpanPart(int rowIndex, int column)
        {
            return null != _spanParts && _spanParts.TryGetValue((rowIndex, column), out PDFLayoutBlock part) ? part : null;
        }

        /// <summary>
        /// The cell at the row and column - or, if that place is spanned by a cell from a row above, that cell.
        /// Columns spanned from the left are skipped (null).
        /// </summary>
        private CellReference GetCellOrSpanningCell(int rowindex, int col)
        {
            CellReference cref = this.AllCells.AllCells[rowindex, col];
            if (null != cref && cref.Type == CellContentType.SpannedRow)
            {
                int from = GetStartingRowForRowSpanFromAbove(rowindex, col);
                cref = from >= 0 ? this.AllCells.AllCells[from, col] : null;
            }
            return cref;
        }

        /// <summary>
        /// Clears the split state at the end of the row.
        /// </summary>
        private void ClearRowSplit()
        {
            if (null != _split)
                EndSplitReEntry(_split);
            _split = null;
        }

        private static void EndSplitReEntry(RowSplitState split)
        {
            if (null != split.ReEntry)
            {
                split.ReEntry.Return();
                split.ReEntry = null;
            }
        }

        private static PDFLayoutBlock LastBlockIn(PDFLayoutRegion region)
        {
            for (int i = region.Contents.Count - 1; i >= 0; i--)
            {
                if (region.Contents[i] is PDFLayoutBlock block)
                    return block;
            }
            return null;
        }

        //
        // the overflow hook
        //

        /// <summary>
        /// Content in a cell of the row being split has overflowed its piece. Moves the row whole to a fresh page
        /// (once, for a row kept together that is not at the top of its page), or carries the cell on in the next piece.
        /// </summary>
        protected internal override bool TryContinueInNextPiece(PDFLayoutBlock block, Stack<PDFLayoutBlock> inner, PDFLayoutBlock tomove, Unit requiredHeight, ref PDFLayoutRegion region, ref PDFLayoutBlock innerBlock, out bool newPage)
        {
            newPage = false;
            var split = _split;
            if (null == split || this.Context.IsMeasuring)
                return false;
            if (block != split.Pieces[split.PieceIndex])
            {
                if (split.Pieces.Contains(block) && this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Overflow reached piece " + (split.Pieces.IndexOf(block) + 1) + " of row " + (split.RowIndex + 1) + ", but content is being laid out in piece " + (split.PieceIndex + 1));
                return false;
            }
            if (split.InHook || split.Clipped)
            {
                if (this.Context.ShouldLogDebug)
                    this.Context.TraceLog.Add(TraceLevel.Debug, TableEngineLogCategory, "Overflow of row " + (split.RowIndex + 1) + " not taken: " + (split.InHook ? "the row is already moving" : "the row is clipped"));
                return false;
            }

            //Content that does not fit an empty piece at the top of a page (a line or image taller than a page)
            //would only make another empty piece, and another. It stays where it is, clipped (and reported).
            if (!CellHasContent(block, split.Column) && (split.PieceIndex > 0 || split.MovedWhole || IsRowAtTopOfItsPage(block)))
            {
                split.Clipped = true;
                return false;
            }

            //A block the table is in should not split, and is not at the top of its page (an avoid block, or the row of
            //an outer table): it moves whole first, with this row in it, so let the overflow carry on up to it.
            if (!split.IsSplit && !split.MovedWhole && block.Parent is PDFLayoutBlock tableBlock && HasAvoidAncestorThatWouldMove(tableBlock))
                return false;

            split.InHook = true;
            try
            {
                if (!split.IsSplit && !ShouldSplitNow(split, block))
                {
                    if (this.MoveSplitRowWhole(split))
                    {
                        //The whole row is on a fresh page now - the content carries on where it was.
                        newPage = true;
                        return true;
                    }
                }

                return this.ContinueInNextPiece(split, block, inner, tomove, ref region, ref innerBlock, out newPage);
            }
            finally
            {
                split.InHook = false;
            }
        }

        /// <summary>
        /// Returns true if the row should split now, rather than move whole to a fresh page first.
        /// </summary>
        private bool ShouldSplitNow(RowSplitState split, PDFLayoutBlock piece)
        {
            if (split.MovedWhole)
                return true; //moved once already (R3)
            if (IsRowAtTopOfItsPage(piece))
                return true; //moving would not give it more space (R3a)
            int groupStart = this.GetSplitGroupStart(split.RowIndex);
            if (groupStart < split.RowIndex)
            {
                //A row in a rowspan group moves with its group - unless the group cannot move (its first row has split,
                //or is at the top of its page already), when the row splits where it is.
                PDFLayoutBlock first = this._tblRef.AllRows[groupStart].Block;
                if (null != GetSplitRowLastPiece(groupStart) || null == first || IsRowAtTopOfItsPage(first))
                    return true;
            }
            if (split.AllowSplitInPlace && CellHasContent(piece, split.Column))
                return true; //break-inside: auto, and something of the cell fits (A1)

            return false;
        }

        /// <summary>
        /// True if only repeated header rows are above the row in its table, and the table is at the top of its page or column.
        /// </summary>
        private bool IsRowAtTopOfItsPage(PDFLayoutBlock piece)
        {
            return IsFirstInItsPageOrColumn(piece);
        }

        /// <summary>
        /// True if every item before the row block in the region is a repeated header row of this table
        /// (so the row is, in effect, the first in its table). Used by LayoutEngineBase.IsFirstInItsPageOrColumn.
        /// </summary>
        internal bool HasOnlyRepeatedRowsBefore(PDFLayoutItem rowBlock, PDFLayoutRegion region)
        {
            foreach (PDFLayoutItem item in region.Contents)
            {
                if (item == rowBlock)
                    return true;
                if (!(item is PDFLayoutBlock other) || !IsRepeatingRow(other.Owner))
                    return false;
            }
            return false;
        }

        private bool IsRepeatingRow(IComponent owner)
        {
            if (!this.AllCells.HasRepeats)
                return false;
            foreach (RowReference rref in this.AllCells.RepeatRows)
            {
                if (rref.Row == owner)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// True if the cell in the column of the piece has any content laid out in it - a closed line or block,
        /// at any depth (the content may be inside an open block in the cell).
        /// </summary>
        private static bool CellHasContent(PDFLayoutBlock piece, int column)
        {
            if (column < 0 || column >= piece.Columns.Length)
                return false;
            PDFLayoutBlock cell = LastBlockIn(piece.Columns[column]);
            return null != cell && BlockHasContent(cell);
        }

        private static bool BlockHasContent(PDFLayoutBlock block)
        {
            foreach (PDFLayoutRegion col in block.Columns)
            {
                foreach (PDFLayoutItem item in col.Contents)
                {
                    if (item.IsClosed && item.Height > Unit.Zero)
                        return true;
                    if (!item.IsClosed && item is PDFLayoutBlock inner && BlockHasContent(inner))
                        return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Moves the row, with the cells laid out so far, to a fresh page, below the repeated header rows. Returns false if it cannot.
        /// </summary>
        private bool MoveSplitRowWhole(RowSplitState split)
        {
            if (split.MovedWhole)
                return false;

            PDFLayoutBlock row = split.Pieces[0];
            GridReference origGrid = this.AllCells.CurrentGrid;
            PDFLayoutBlock origTable = origGrid.TableBlock;
            PDFLayoutRegion origRegion = origTable.CurrentRegion;

            //Take the row (still open, with the cell being laid out) out of the table first,
            //so closing the table does not close it.
            if (origRegion.Contents.Count == 0 || origRegion.Contents[origRegion.Contents.Count - 1] != row)
                return false;

            //A row in a rowspan group moves with the rows of its group above it, which must be just above it in this grid
            int groupStart = this.GetSplitGroupStart(split.RowIndex);
            var previous = new List<PDFLayoutBlock>();
            for (int i = groupStart; i < split.RowIndex; i++)
            {
                PDFLayoutBlock prev = this._tblRef.AllRows[i].Block;
                if (null == prev)
                    continue;
                int at = origRegion.Contents.IndexOf(prev);
                if (at < 0 || at != origRegion.Contents.Count - 1 - (split.RowIndex - i))
                    return false; //the group is not together at the end of this grid - it splits where it is
                previous.Add(prev);
            }

            origRegion.RemoveItem(row);
            foreach (PDFLayoutBlock prev in previous)
                origRegion.Contents.Remove(prev);

            //The table is splitting here (it may be one that should not, but has already moved once)
            this.MarkTableSplitting(origTable);

            origGrid.EndRowIndex = groupStart - 1;
            Size origSize = origGrid.CalculateContentSize();
            if (!origTable.IsClosed)
                origTable.Close();
            origTable.SetContentSize(origSize.Width, origSize.Height);

            PDFLayoutRegion tregion = origRegion;
            PDFLayoutBlock tblock = origTable;
            this._rowIndex = groupStart;
            bool newPage;
            if (!this.MoveToNextRegion(Unit.Zero, ref tregion, ref tblock, out newPage))
            {
                //Cannot move: put the rows back where they were
                origTable.ReOpen();
                origRegion.ReOpen(includeChildren: false);
                foreach (PDFLayoutBlock prev in previous)
                    origRegion.Contents.Add(prev);
                origRegion.Contents.Add(row);
                this._rowIndex = split.RowIndex;
                return false;
            }
            this._rowIndex = split.RowIndex;

            if (origGrid.EndRowIndex < 0)
                origTable.ExcludeFromOutput = true; //nothing left in the old grid
            else if (groupStart < split.RowIndex && groupStart > 0 && IsOnlyRepeatingHeadersAbove(groupStart))
                HideRowsAbove(groupStart); //a group that moves leaves no header rows alone behind it (as MovePreviousRows)

            split.MovedWhole = true;

            //Repeat the header rows at the top of the new grid, then put the row back in below them
            Unit repeath = this.LayoutRepeatingRowsForSplit(split);

            GridReference grid = this.AllCells.CurrentGrid;
            PDFLayoutRegion newRegion = grid.TableBlock.CurrentRegion;
            Unit y = repeath;
            foreach (PDFLayoutBlock prev in previous)
            {
                newRegion.AddExistingItem(prev);
                prev.Offset(0, y - prev.TotalBounds.Y);
                y += prev.Height;
            }
            newRegion.AddExistingItem(row);
            row.Offset(0, y - row.TotalBounds.Y);
            //rows are placed by their offset, not the region's used size (as StartNewTableInAnotherRegion)
            newRegion.UsedSize = Size.Empty;
            this._rowOffset = y;

            Unit h = grid.AvailableSpace.Height - y;
            row.ResetAvailableHeight(h, true);
            split.PieceHeights[0] = h;

            //A new page smaller than the space the row had (a named page of another size) cannot hold what is
            //already laid out in the row: what is past the bottom of the page is cut off. Never silently.
            Unit laidOut = LaidOutHeight(row);
            if (laidOut > h)
                LogLostContentMessage(this.Context, row, "Row " + (split.RowIndex + 1) + " of " + DescribeComponent(this.CounterComponent) + " moved to a new page with less space than it had, so the content already laid out in it is cut off at the bottom of the page.");

            if (this.Context.ShouldLogVerbose)
                this.Context.TraceLog.Add(TraceLevel.Verbose, TableEngineLogCategory, "Moved row " + (split.RowIndex + 1) + " of " + DescribeComponent(this.CounterComponent) + " whole to a new page, as it does not fit the space left, with a height of " + h);

            return true;
        }

        /// <summary>
        /// The first row of the rowspan group the row is in (the row itself if it is not spanned from a row above).
        /// </summary>
        private int GetSplitGroupStart(int rowIndex)
        {
            if (rowIndex > 0 && IsRowSpannedFromPreviousRow(rowIndex))
                return Math.Max(0, GetRowspanGroupStart(rowIndex - 1));
            return rowIndex;
        }

        /// <summary>
        /// The height of the content laid out in the row so far: the closed cells, and the closed content of the cell
        /// that is open. What is still being placed (an open line or block in that cell) is not counted - it is the
        /// content that did not fit, and it carries on wherever the row goes.
        /// </summary>
        private static Unit LaidOutHeight(PDFLayoutBlock row)
        {
            Unit max = Unit.Zero;
            foreach (PDFLayoutRegion col in row.Columns)
            {
                Unit h = col.UsedSize.Height;
                PDFLayoutItem last = col.Contents.Count > 0 ? col.Contents[col.Contents.Count - 1] : null;
                if (last is PDFLayoutBlock cell && !cell.IsClosed)
                {
                    Unit inner = Unit.Zero;
                    foreach (PDFLayoutRegion cellCol in cell.Columns)
                        inner = Unit.Max(inner, cellCol.UsedSize.Height);
                    h += inner + cell.Position.Padding.Top + cell.Position.Margins.Top;
                }
                max = Unit.Max(max, h);
            }
            return max;
        }

        /// <summary>
        /// The table splits from here on (it may be one that should not split, but is too tall): its blocks must say so.
        /// </summary>
        private void MarkTableSplitting(PDFLayoutBlock table)
        {
            this._splitDespiteAvoid = true;
            table.OverflowSplit = OverflowSplit.Any;
        }

        /// <summary>
        /// Lays out the repeating header rows at the top of the current (new) grid, with the styles at the level of the table.
        /// </summary>
        private Unit LayoutRepeatingRowsForSplit(RowSplitState split)
        {
            StyleStack orig = this.Context.StyleStack;
            PDFLayoutBlock origRowblock = this._rowblock;
            this.Context.StyleStack = split.TableLevelStyles.Clone();
            try
            {
                return this.DoLayoutRepeatingRows(split.RowIndex);
            }
            finally
            {
                this.Context.StyleStack = orig;
                this._rowblock = origRowblock;
            }
        }

        /// <summary>
        /// Closes the cell's blocks in this piece, moves on to the next piece (creating it on a new page if needed),
        /// and starts the cell's blocks again in the same column there.
        /// </summary>
        private bool ContinueInNextPiece(RowSplitState split, PDFLayoutBlock piece, Stack<PDFLayoutBlock> inner, PDFLayoutBlock tomove, ref PDFLayoutRegion region, ref PDFLayoutBlock innerBlock, out bool newPage)
        {
            newPage = false;
            PDFLayoutRegion origRegion = region;
            PDFLayoutBlock origBlock = innerBlock;
            int i = split.PieceIndex;

            //The space this piece has now - it can have changed since it was opened, if a block it is in moved
            split.PieceHeights[i] = piece.AvailableBounds.Height;
            bool hasNext = i + 1 < split.Pieces.Count;

            //A new piece can only be made from the last piece, which is on the last page.
            if (!hasNext && split.ReEntry != null)
                return false;

            //A block that should not split moves on to the next piece with the content
            if (null != tomove)
                (tomove.Parent as PDFLayoutBlock).CurrentRegion.RemoveLastItem();

            //Close the cell's blocks in this piece, from the inside out, adding each one's size to the region it is in.
            //A block may already be closed (a nested table closes its grid before it moves on), but its size has not
            //been added - as when moving to a new page (LayoutEnginePage.MoveToNextPage), add it anyway.
            var innerList = new List<PDFLayoutBlock>(inner); //outermost first
            for (int k = innerList.Count - 1; k >= 0; k--)
            {
                PDFLayoutBlock child = innerList[k];
                if (!child.IsClosed)
                    child.Close();
                PDFLayoutRegion parentRegion = (k == 0) ? piece.CurrentRegion : ((PDFLayoutBlock)child.Parent).CurrentRegion;
                parentRegion.AddToSize(child);
            }

            PDFLayoutBlock target;
            if (hasNext)
            {
                EndSplitReEntry(split);
                target = split.Pieces[i + 1];
                if (target.IsClosed)
                    split.ReEntry = this.DocumentLayout.ReEnter(target);
            }
            else
            {
                target = this.CreateNextRowPiece(split, piece);
                if (null == target)
                {
                    LogLostContentMessage(this.Context, piece, "Row " + (split.RowIndex + 1) + " of " + DescribeComponent(this.CounterComponent) + " could not carry on onto a new page, so the rest of it is not laid out.");
                    this.ContinueLayout = false;
                    return false;
                }
            }

            newPage = true;
            split.PieceIndex = i + 1;
            this._rowblock = target;
            target.SetCurrentColumn(split.Column);
            CopyColumnBounds(split.Pieces[0], target, split.Column);

            //Start the cell's blocks again in the same column of the next piece, from the outside in
            PDFLayoutBlock current = target;
            for (int k = 0; k < innerList.Count; k++)
            {
                PDFLayoutBlock child = innerList[k];
                current = child.Engine.CloseCurrentBlockAndStartNewInRegion(child, current.CurrentRegion);
            }

            region = current.CurrentRegion;
            innerBlock = current;

            if (null != tomove)
            {
                Unit origHeight = region.UsedSize.Height;
                region.AddExistingItem(tomove);
                tomove.ResetAvailableHeight(region.AvailableHeight - origHeight, true);
                region = origRegion;
                innerBlock = origBlock;
            }

            if (this.Context.ShouldLogVerbose)
                this.Context.TraceLog.Add(TraceLevel.Verbose, TableEngineLogCategory, "Carried cell " + (split.Column + 1) + " of row " + (split.RowIndex + 1) + " of " + DescribeComponent(this.CounterComponent) + " on into piece " + (i + 2) + " of the row");

            return true;
        }

        /// <summary>
        /// Closes the piece and the table grid it is in, moves the table on to the next page or column (a new grid),
        /// repeats the header rows there, and creates the next piece of the row below them. Returns null if the table cannot move on.
        /// </summary>
        private PDFLayoutBlock CreateNextRowPiece(RowSplitState split, PDFLayoutBlock piece)
        {
            if (!piece.IsClosed)
                piece.Close();

            GridReference grid = this.AllCells.CurrentGrid;
            grid.SetRowBlock(split.RowIndex, piece);
            grid.EndRowIndex = split.RowIndex;

            PDFLayoutBlock table = grid.TableBlock;
            Size gridSize = grid.CalculateContentSize();
            if (!table.IsClosed)
                table.Close();
            table.SetContentSize(gridSize.Width, gridSize.Height);
            this.MarkTableSplitting(table);

            PDFLayoutRegion tregion = table.CurrentRegion;
            PDFLayoutBlock tblock = table;
            this._rowIndex = split.RowIndex;

            bool newPage;
            if (!this.MoveToNextRegion(Unit.Zero, ref tregion, ref tblock, out newPage))
                return null;

            //BeginNewGrid ends the previous grid at the row before - but this row is in both.
            grid.EndRowIndex = split.RowIndex;

            this.LayoutRepeatingRowsForSplit(split);

            GridReference next = this.AllCells.CurrentGrid;
            PDFLayoutBlock newTable = next.TableBlock;
            Unit h = next.AvailableSpace.Height - this._rowOffset;

            PDFLayoutBlock nextPiece = newTable.BeginNewContainerBlock(split.Row, this, split.RowStyle, split.RowPosition.DisplayMode);
            nextPiece.OverflowSplit = piece.OverflowSplit;
            Rect total = new Rect(Unit.Zero, this._rowOffset, newTable.AvailableBounds.Width, h);
            PDFColumnOptions rowOpts = new PDFColumnOptions() { AlleyWidth = Unit.Zero, AutoFlow = false, ColumnCount = this.AllCells.TotalColumnCount };
            nextPiece.InitRegions(total, split.RowPosition, rowOpts, this.Context);
            nextPiece.BlockRepeatIndex = piece.BlockRepeatIndex + 1;
            piece.IsContinued = true;

            CopyColumnBounds(split.Pieces[0], nextPiece);
            next.SetRowBlock(split.RowIndex, nextPiece);
            this._tblRef.SplitRowPieces.Add(nextPiece);

            split.Pieces.Add(nextPiece);
            split.PieceHeights.Add(h);

            return nextPiece;
        }

        /// <summary>
        /// Gives the columns of a later piece the same offsets and widths as the first piece's.
        /// </summary>
        private static void CopyColumnBounds(PDFLayoutBlock from, PDFLayoutBlock to)
        {
            for (int c = 0; c < from.Columns.Length && c < to.Columns.Length; c++)
                CopyColumnBounds(from, to, c);
        }

        /// <summary>
        /// Gives one column of a later piece the same offset and width as the first piece's
        /// (set when its cell started, by DoLayoutRowCells).
        /// </summary>
        private static void CopyColumnBounds(PDFLayoutBlock from, PDFLayoutBlock to, int c)
        {
            if (from == to || c >= from.Columns.Length || c >= to.Columns.Length)
                return;
            Rect src = from.Columns[c].TotalBounds;
            Rect dest = to.Columns[c].TotalBounds;
            dest.X = src.X;
            dest.Width = src.Width;
            to.Columns[c].TotalBounds = dest;
        }
    }
}
