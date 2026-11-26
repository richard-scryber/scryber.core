# Table rows that don't fit on the page: plan and checklist

- **Branch:** `feature/table-row-split`, from master at 9.11.0 (01f67102)
- **Owner:** Scryber Core Engine session
- **Status:** plan agreed 26 Nov 2026; nothing built yet
- **Tests:** `Scryber.UnitLayouts/TableSplit_Tests.cs` and `Scryber.UnitLayouts/AvoidBreak_Tests.cs`

## Why

Three bugs, all checked on 9.11.0 against Chrome's print output (headless, `--print-to-pdf`):

1. **A table row taller than a page loses content without warning.** The row's base style is `Overflow.Split = Never` with `Overflow.Action = Clip` (`TableRow.GetBaseStyle`). The engine moves the row to a new page, caps it at one page tall and clips the rest. In one test, 13 lines disappeared.
2. **A `break-inside: avoid` block taller than a page runs away.** `LayoutEngineBase.MoveToNextRegion` moves it to a new page on every overflow. One test produced 110 blank pages.
3. **`break-inside: auto` on a row is ignored.** The table engine never reads the row's own split setting, so there's no way to let a row break.

## The rules (agreed with Richard, 26 Nov)

Every row starts out as `break-inside: avoid` through its base style, as now. A stylesheet that wants a row to break sets `break-inside: auto` (or `page-break-inside: auto`).

**Default rows (avoid):**

- **R1.** A row that fits the space left on the page stays there.
- **R2.** A row that doesn't fit the space left, but would fit a fresh page, moves whole to the next page, and the header rows repeat above it. This is today's behaviour.
- **R3.** A row taller than a fresh page moves once, then splits from the top of the new page. Chrome does the same with `tr { break-inside: avoid }`.
- **R3a.** A tall row that is already at the top of a page (or of the first content on a page) doesn't move. It splits where it is, so no page is left blank.

**Rows set to `break-inside: auto`:**

- **A1.** The row splits where it is, provided the minimum fits on the current page: the first line of every cell that has content, plus the cell's top padding and border.
- **A2.** If less than that fits, the row moves to the next page, as in R2 or R3.

**Blocks and tables set to `break-inside: avoid`:**

- **B1.** One that fits a fresh page moves there whole. This is today's behaviour.
- **B2.** One taller than a fresh page (or column) moves once, then splits. It never moves twice.

**Everywhere:**

- **N.** Content is never dropped silently. Where something is still clipped (an explicit `height`, `overflow: hidden`, a line taller than a whole page), the trace log gets a warning naming the element.

### What a split row looks like (from Chrome)

These come from Chrome test cases r6b, r6d and r7b, kept in the scratchpad's `tidewell/rows` folder.

- Every cell starts on the page where the row starts, including cells that fit easily.
- On each page, the row is a "piece":
  - The first piece reaches down to the bottom of its page.
  - A middle piece fills the whole content area under the repeated header rows.
  - The last piece is as tall as the tallest cell's last part.
- Every cell has a part in every piece, even an empty one, with its side borders drawn.
- Borders are sliced. A piece that continues on the next page has no bottom border, and the piece that continues it has no top border. Each piece paints its own background.
- The next row starts after the last piece.

## How the split works

This follows Richard's model: lay out cell 1 across the pages it needs, go back to the first page, lay out cell 2, and so on.

1. **Lay the row out as now**, bounded to one page. If it fits (R1), stop there. If it fits a fresh page and the row is set to avoid (R2), use the existing move.
2. **Otherwise, enter split mode.** Throw away the first layout, using the same measure-and-discard approach as shrink-to-fit, then:
   - Create piece P0 from the space left on this page. Its height is fixed from the start.
   - Lay out cell 1 into P0. When it overflows, the cell asks the table engine for the next piece; it doesn't move its block to a new page itself. The engine creates P1 as a new grid on the next page, with the header rows repeated (`StartNewTableInAnotherRegion`), and cell 1 carries on there, then into P2 and beyond.
   - Go back to P0 and lay out cell 2 from the top, then cell 3 and the rest. Each carries on into pieces that already exist, and a new piece is created only when a cell runs past the last one.
   - "Go back" means pointing the row block and region at P0. Layout pages are never recreated or reopened, because they all stay in memory until rendering.
3. **Finish the row.** Every piece except the last keeps its fixed height. The last piece's height is the tallest cell's last part. Fill in the empty cell parts, slice the borders, and start the next row in the last piece's grid.

The pieces are made by flowing the cells, not by laying each cell out at full height and cutting it at the page edge afterwards. Flowing keeps the normal break handling inside cells working, so images, avoid blocks, nested tables and lines are never sliced through.

## Risks to settle before building (Phase 0)

- **Content that depends on the page.** Cell 2 is laid out on page 1 while the document already has a page 2. Page numbers, counters, links, outline entries and artefacts all have to use the piece's page, not `DocumentLayout.CurrentPage`. This needs finding out how each of them reads the current page.
- **Page closing.** Check that nothing finishes a page when the next one is created. Look at headers and footers, `page-count` and the page's final size.
- **Measuring passes.** A row never splits while `Context.IsMeasuring` is set: shrink-to-fit, flex content measuring and inline-block tables.
- **Other engines.** `LayoutEngineCSSTable` and `LayoutEngineFlexGrid` both inherit from `LayoutEngineTable`, so CSS `display: table` and CSS grid get this behaviour as well. They need tests of their own.
- **Columns.** In a multi-column region, the "next page" may be the next column.
- **Speed.** A row is laid out twice only when it doesn't fit. Rows that fit take the existing path unchanged.

## Checklist

### Phase 0: groundwork

- [ ] Build Chrome reference PDFs for every test below. Put the generator script in the repo (`Scryber.UnitLayouts/Plans/chrome/`) so the references can be rebuilt.
- [ ] Find out how page numbers, counters, links and artefacts get their page (risk 1), and write down the answer here.
- [ ] Confirm that pages stay open (risk 2).
- [ ] Decide the open questions below.

### Phase 1: never silent (small)

- [ ] Add a warning wherever row content is clipped: the row base `Clip`, an explicit row height, or a cell with `overflow: hidden`.
- [ ] Add a warning when a block is truncated because it is taller than its region.
- [ ] Write tests N1 to N4.

### Phase 2: avoid falls back to a split (about 1 day)

- [ ] `LayoutEngineBase.MoveToNextRegion`, where `OverflowSplit.Never` moves the block (about line 2915): move once, and if the block is already at the top of a fresh region, split it.
- [ ] Table: `CanSplitTable` / `MoveFullTableToNextRegion` get the same move-once rule.
- [ ] Repeat the Tidewell repros c2c, c2e and c2f, and compare them with Chrome.
- [ ] Write tests Avoid_01 to Avoid_08.

### Phase 3: splitting rows (3 to 5 days)

- [ ] The table engine reads the row's `OverflowSplit` (R and A rules).
- [ ] Add split mode to `DoLayoutTableRow`: discard the first layout, create P0, and keep the list of pieces.
- [ ] Add the hook that lets a cell that overflows ask the table engine for its next piece.
- [ ] Go back to P0 for each following cell by switching the row and region pointers.
- [ ] Final heights: fixed pieces, the last piece sized to the tallest cell, empty cell parts filled in.
- [ ] Slice borders in both border models (`LayoutEngineTable_BorderModel`), and paint backgrounds on every piece.
- [ ] Repeat the header rows above every piece, and place the footer rows after the last piece.
- [ ] Write the tests in groups A to F, H and I, and N, except those marked phase 4.

### Phase 4: harder cases (2 to 3 days)

- [ ] Rowspan groups taller than a page (`MovePreviousRows`, `LayoutEngineTable_RowSpanMarker`).
- [ ] `vertical-align: middle` and `bottom` in split cells, following Chrome.
- [ ] Nested tables that split inside a split cell.
- [ ] CSS grid and `display: table`.
- [ ] Write the tests in group G, and the ones marked phase 4 (60, 79, 81, 82).

### Phase 5: release

- [ ] Full suite green; every TableSplit and Avoid test compared with its Chrome PDF.
- [ ] Changelog entry. Note it as a layout change, because rows that used to be clipped now carry on, so page counts can grow.
- [ ] Docs: `break-inside` / `page-break-inside` on `tr`, and the default.
- [ ] Tell the Product Owner, so "what's changed" gets a line.

## Unit tests

In every test:

- Assert where things end up: page, piece, cell and position.
- Count every line or item, so nothing is lost.
- Check the page count, so nothing runs away.
- Check the result against Chrome.

Use A4 at 20pt margins and Helvetica 12pt unless the test says otherwise.

### A. Unchanged behaviour (TableSplit_01 to 09)

| # | Test | Expect |
|---|---|---|
| 01 | RowFitsSpaceLeft_StaysPut | R1, identical to 9.11.0 |
| 02 | RowFitsFreshPage_MovesWhole | R2, whole row on page 2 |
| 03 | MovedRow_HeaderRepeats | thead above the moved row |
| 04 | ManySmallRows_PaginateAsBefore | 200 short rows, same pages as 9.11.0 |
| 05 | TableAvoid_FitsFreshPage_MovesWhole | B1 for a table |
| 06 | MovedRow_PreviousRowBehaviour | records today's "Row A goes too" until the open question is decided |
| 07 | RowJustFitsExactly | a row exactly as tall as the space left is not moved |
| 08 | RowOnePointTooTall_Moves | the boundary case for R2 |
| 09 | FooterRowsStillAtEnd | tfoot placement unchanged |

### B. Tall text rows, default avoid (TableSplit_10 to 19)

| # | Test | Expect |
|---|---|---|
| 10 | OneCellTallerThanPage_MovesOnceThenSplits | R3, every line present, no line cut |
| 11 | ThreeColumns_MiddleTall | Chrome r6b: left and right on the first piece, the middle carries on, empty parts keep their borders |
| 12 | ThreeColumns_RightRunsLongest | Chrome r6d: the right cell makes a third piece and the middle reuses the second |
| 13 | TwoTallCells_LastPieceIsTallest | the last piece's height is the tallest cell's last part |
| 14 | RowSpansThreePages | P0, two full middle pieces, and the last piece |
| 15 | TallRowAtTopOfPage_SplitsInPlace | R3a, no blank page |
| 16 | NextRowStartsAfterLastPiece | position of the following row |
| 17 | HeaderRepeatsAboveEveryPiece | thead on pages 2 and 3 |
| 18 | FooterAfterLastPiece | tfoot only at the end |
| 19 | FirstRowTall_HeaderNotLeftAlone | the thead isn't stranded at the bottom of page 1 |

### C. Rows set to break-inside: auto (TableSplit_20 to 29)

| # | Test | Expect |
|---|---|---|
| 20 | AutoRow_SplitsInPlace | A1, Chrome s40: the row starts on page 1 |
| 21 | AutoRow_TooLittleRoom_Moves | A2, Chrome s54 |
| 22 | AutoRow_PageBreakInsideAlias | `page-break-inside: auto` works the same |
| 23 | AutoRow_FitsSpaceLeft_Unchanged | auto makes no difference when the row fits |
| 24 | AutoRow_FromClass | set from a stylesheet class, not inline |
| 25 | AutoRow_BoundExpression | `break-inside: {{model.split}}` |
| 26 | AutoOnTable_RowsStillAvoid | auto on the table doesn't change the rows' default |
| 27 | AvoidOnTable_AutoRows | the table moves once, then its auto rows split |
| 28 | AutoRow_MinimumIsFirstLineOfEachCell | checks the A1 boundary |
| 29 | MixedAutoAndAvoidRows | each row follows its own setting |

### D. Mixed media cells (TableSplit_30 to 39)

| # | Test | Expect |
|---|---|---|
| 30 | ImageInCell_NotSliced | an image that doesn't fit the piece moves whole to the next piece |
| 31 | ImageTallerThanPage_InCell | follows Chrome: scaled to fit or clipped with a warning |
| 32 | SvgInCell_NotSliced | the same for an inline `<svg>` |
| 33 | TextImageText_OrderKept | order kept across pieces |
| 34 | InlineImageInLine_LineMovesWhole | a line with a tall inline image moves as one line |
| 35 | ImageCellBesideTextCell | an image cell and a tall text cell side by side |
| 36 | CellBackgroundImage_EachPiece | the background is painted in every piece |
| 37 | ImageWithCaptionBlock | figure/caption kept together if avoid |
| 38 | DataUrlImagesInRows | `{{#each}}` rows with images |
| 39 | ChartSvgInTallRow | Chart.svg beside long text |

### E. Big fonts (TableSplit_40 to 49)

| # | Test | Expect |
|---|---|---|
| 40 | LargeFont36pt_BreaksBetweenLines | no line cut in half |
| 41 | LineTallerThanSpaceLeft_GoesToNextPiece | that cell's part on the first piece is empty |
| 42 | MixedFontSizesInOneCell | breaks fall on line boundaries |
| 43 | LargeLineHeight | `line-height: 3` |
| 44 | HeadingInCell_WithMargins | an h1 at the start of a cell's continuation |
| 45 | LargeFontInOneCellSmallInOthers | the pieces are shared correctly |
| 46 | LineTallerThanAWholePage | placed and clipped, with a warning (N) |
| 47 | LargeFontHeaderRows | a tall thead leaves less room in each piece |
| 48 | CustomFontInSplitCell | an OpenType font, measured correctly in every piece |
| 49 | LetterSpacingAndWordSpacing | the measurement path that uses spacing |

### F. Blocks inside cells (TableSplit_50 to 64)

| # | Test | Expect |
|---|---|---|
| 50 | DivsWithMarginsPaddingBorders | the split falls between blocks |
| 51 | BlockSplitsInsideItsText | the div's border is sliced too |
| 52 | AvoidBlockInCell_MovesToNextPiece | an avoid block inside a cell |
| 53 | AvoidBlockInCell_TallerThanPage | B2 inside a split cell |
| 54 | OrderedListInCell_NumbersContinue | numbering carries on in the next piece |
| 55 | FlexContainerInCell | flex items aren't sliced |
| 56 | RelativeBlockInCell | the offset is kept after a split |
| 57 | PageBreakBeforeInsideCell | follows Chrome |
| 58 | CellPadding_TopFirstBottomLast | the top padding only on the first piece, the bottom only on the last |
| 59 | CellBackgroundColour_EachPiece | every piece painted |
| 60 | VerticalAlignMiddle_SplitCell | follows Chrome (phase 4) |
| 61 | PageNumberInSplitCell | shows the page it is actually on (risk 1) |
| 62 | CounterInSplitCell | CSS counters correct across pieces |
| 63 | LinkInSplitCell | the link annotation is on the right page |
| 64 | FloatInCell | a float near the split point |

### G. Nested tables (TableSplit_70 to 79)

| # | Test | Expect |
|---|---|---|
| 70 | NestedTableFitsPiece | unchanged |
| 71 | NestedTableAcrossPieces | the inner rows paginate and the inner thead repeats |
| 72 | NestedTallRowInsideTallRow | two levels of splitting |
| 73 | NestedRowsAvoid_MoveWithinPieces | inner rows move whole to the next piece |
| 74 | NestedTableBesideTextCell | the pieces are shared correctly |
| 75 | NestedTableWithBorderCollapse | slicing in both border models |
| 76 | ThreeLevelsDeep | no runaway, everything present |
| 77 | NestedTableWithImages | combines D and G |
| 78 | NestedAutoRowInsideAvoidRow | each level follows its own rule |
| 79 | NestedTableInRowspanCell | phase 4 |

### H. Table structure (TableSplit_80 to 89)

| # | Test | Expect |
|---|---|---|
| 80 | ColspanTallRow | a spanning cell splits |
| 81 | RowspanGroupTallerThanPage | phase 4 |
| 82 | RowspanIntoTallRow | phase 4 |
| 83 | BorderSeparateWithSpacing_Sliced | `border-collapse: separate` |
| 84 | ExplicitRowHeightTallerThanPage | clips, with a warning (N) |
| 85 | CellOverflowHidden | clips, with a warning (N) |
| 86 | EmptyAndHiddenCells | empty parts are drawn and `display: none` cells are skipped |
| 87 | EachBoundRows_OneTall | rows from `{{#each}}` |
| 88 | ColumnWidthsSameOnEveryPiece | the grid is identical on every page |
| 89 | CaptionOnSplitTable | the caption only on the first page |

### I. Other contexts (TableSplit_90 to 99)

| # | Test | Expect |
|---|---|---|
| 90 | CssGridItemTallerThanPage | `LayoutEngineFlexGrid` |
| 91 | CssDisplayTableTallRow | `LayoutEngineCSSTable` |
| 92 | TableInMultiColumn | the next piece is the next column |
| 93 | TableInFixedHeightContainer | no split, clips with a warning |
| 94 | TableInAbsoluteBlock | no split |
| 95 | InlineBlockTable_MeasuringNeverSplits | an IsMeasuring pass |
| 96 | TableInHeaderOrFooter | never split |
| 97 | ContinuationHeaderWithSplitRow | page headers and footers on every page |
| 98 | NamedPageChangeMidRow | `@page` size changes across pieces |
| 99 | LandscapePageSplit | a different page height |

### J. Blocks set to avoid (Avoid_01 to 08)

| # | Test | Expect |
|---|---|---|
| 01 | AvoidBlockFits_MovesWhole | B1, unchanged |
| 02 | AvoidBlockTallerThanPage_MovesOnceThenSplits | B2, Tidewell c2c, page count bounded |
| 03 | AvoidBlockAtTopOfPage_SplitsInPlace | no blank page |
| 04 | NestedAvoidBlocks | the inner block moves within the outer one |
| 05 | AvoidTableTallerThanPage | B2 for a table (c2e) |
| 06 | AvoidInMultiColumn | moves once to the next column |
| 07 | AvoidAfterPageBreakBefore | no extra blank page |
| 08 | AvoidBoundRepeat_NoRunaway | `{{#each}}` of tall avoid blocks (c2f) |

### K. Never silent (N1 to N4, in TableSplit_Tests)

| # | Test | Expect |
|---|---|---|
| N1 | ClippedRow_WarnsInTraceLog | `CollectorTraceLog` holds a warning naming the row |
| N2 | ClippedCell_Warns | overflow hidden |
| N3 | TruncatedBlock_Warns | a block taller than its region |
| N4 | NoWarningWhenNothingClipped | no false alarms |

That makes 110 tests: 9 + 10 + 10 + 10 + 10 + 15 + 10 + 10 + 10 + 8 + 4.

## Open questions

1. **The previous row moving too.** When a row moves to the next page (R2), Scryber also takes the row above it, and Chrome doesn't. Is that intentional, a kind of orphan control, or should it match Chrome? Until this is decided, test 06 records today's behaviour.
2. **The A1 minimum.** Chrome uses orphans (2 lines). Scryber has no `orphans`/`widows`, so the proposal is the first line of every cell that has content. Should that change if `orphans` is added later?
3. **`break-inside: initial`.** The parser maps it to `Truncate` + `Never`. The CSS initial value is `auto`. Should it be fixed while we're here?
4. **Images taller than a page in a cell (test 31).** Follow Chrome, which is to be checked in Phase 0.
