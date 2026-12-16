# Table rows that don't fit on the page: plan and checklist

- **Branch:** `feature/table-row-split`, from master at 9.11.0 (01f67102)
- **Owner:** Scryber Core Engine session
- **Status:** Phase 1 done 26 Nov 2026. Richard chose option A (re-enterable pages) for Phase 3. `break-inside: initial` is fixed (f4aecf13).
- **Tests:**
  - `Scryber.UnitLayouts/TableSplit_Tests.cs`
  - `Scryber.UnitLayouts/AvoidBreak_Tests.cs`
  - `Scryber.UnitLayouts/CSSTableSplit_Tests.cs`
  - `Scryber.UnitLayouts/GridSplit_Tests.cs`
  - `Scryber.UnitLayouts/RowspanSplit_Tests.cs`

## Why

These bugs were all checked on 9.11.0 against Chrome's print output (headless, `--print-to-pdf`).

1. **A table row taller than a page loses content without warning.** The row's base style is `Overflow.Split = Never` with `Overflow.Action = Clip` (`TableRow.GetBaseStyle`). The engine moves the row to a new page, caps it at one page tall and clips the rest. In one test, 13 lines disappeared.
2. **A `break-inside: avoid` block taller than a page runs away.** `LayoutEngineBase.MoveToNextRegion` moves it to a new page on every overflow. One test produced 110 blank pages.
3. **`break-inside: auto` on a row is ignored.** The table engine never reads the row's own split setting, so there's no way to let a row break.
4. **A tall `display: table-cell` div runs away and then loses content (ct1).** It produces 32 blank pages, then the row is clipped at one page tall.
5. **A grid item taller than a page loses content (g1).** It moves to the next page and is clipped: 31 of 90 lines are lost, with no warning.
6. **An overflowing rowspan loses a whole row (rs1).** A rowspan cell taller than a page leaves a blank page, is clipped, and the row it spans (B1, B2) disappears completely. A tall cell in the second row of a rowspan group (rs3) is clipped.
7. **An image taller than a page in a cell is clipped (q4a).** Chrome slices it across two pages.
8. ~~**The row above moves too.**~~ **Not a bug** (Phase 0). In r3 and r3d, the first row really doesn't fit on page 1 in Scryber, because Scryber doesn't collapse the fillers' paragraph margins: Filler 30 ends 3pt above the bottom margin. So the whole table starts on page 2 (`Started table ... in a new Page`, with the original grid excluded). With more room (r3f), only the tall row moves. Rule P already holds; TableSplit_06 guards it.
9. **An `auto` row loses its end (TableSplit_20 to 25).** A row set to `break-inside: auto` stays on page 1, is cut at the page bottom and continues on page 2 as empty space; 24 of 40 lines vanish.
10. **Two cases throw.** TableSplit_77 (nested table with images in a tall row) gives `PDFLayoutException: ... the current item in this container has not been closed`, and TableSplit_95 (a tall table in an inline-block) gives a `NullReferenceException`.

## The rules (agreed with Richard, 26 Nov)

Every row starts out as `break-inside: avoid` through its base style, as now. A stylesheet that wants a row to break sets `break-inside: auto` (or `page-break-inside: auto`).

**Default rows (avoid):**

- **R1.** A row that fits the space left on the page stays there.
- **R2.** A row that doesn't fit the space left, but would fit a fresh page, moves whole to the next page, and the header rows repeat above it. This is today's behaviour.
- **R3.** A row taller than a fresh page moves once, then splits from the top of the new page. Chrome does the same with `tr { break-inside: avoid }`.
- **R3a.** A tall row that is already at the top of a page (or of the first content on a page) doesn't move. It splits where it is, so no page is left blank.

**Rows set to `break-inside: auto`:**

- **A1.** The row splits where it is, provided the minimum fits on the current page: the first line of every cell that has content, plus the cell's top padding and border. A cell that starts with an image needs the whole image to fit, which is what Chrome does (q4c). When `orphans` and `widows` arrive (issue #127), table cells obey them too, and they replace this minimum.
- **A2.** If less than that fits, the row moves to the next page, as in R2 or R3.

**The rows above a moved row (decided 26 Nov):**

- **P.** A row that moves to the next page never takes the rows above it with it. The only exception is the rows of its own rowspan group (O rules).

**CSS tables and grid (decided 26 Nov, as Scryber does today):**

- **C1.** A `display: table-row` div and a grid row follow the same rules as `<tr>`: they're kept together by default (R1 to R3), and `break-inside: auto` lets them split in place (A1, A2). Scryber already keeps both together today (ct2, g2), so existing templates don't reflow. Chrome splits them in place, as it does for every row that isn't set to avoid.
- **C2.** For grid, the setting is read from the items in the row: if any item in the row is set to avoid, the row is kept together.

**Rowspan groups (O rules, from Chrome rs1 to rs4):**

- **O1.** A rowspan group that fits the space left stays where it is.
- **O2.** A group that fits a fresh page moves there whole, with all its rows, as now (rs2, rs4).
- **O3.** A group taller than a fresh page moves once, then splits. The spanning cell carries on into the pieces, and the extra height of the spanning cell is shared out among the rows it spans, as Chrome does, so the spanned rows are placed down the pieces rather than all on the first (rs1).
- **O4.** A tall cell in one of the group's rows splits under R3, and the spanning cell runs alongside it (rs3).

**Blocks and tables set to `break-inside: avoid`:**

- **B1.** One that fits a fresh page moves there whole. This is today's behaviour.
- **B2.** One taller than a fresh page (or column) moves once, then splits. It never moves twice.

**Everywhere:**

- **I.** An image, SVG or other unbreakable item that doesn't fit the rest of its piece moves to the next piece. If it's taller than a whole page, it's sliced across the pieces like Chrome does (q4a, q4b): drawn once per page and clipped to each page. Until slicing is built (phase 4), it's clipped at the page edge with a warning.
- **N.** Content is never dropped silently. Where something is still clipped (an explicit `height`, `overflow: hidden`, a line taller than a whole page), the trace log gets a warning naming the element.

### What a split row looks like (from Chrome)

These come from Chrome test cases kept in the scratchpad's `tidewell/rows` folder. Phase 0 moves them into the repo.

| Case | What | Chrome | Scryber 9.11.0 |
|---|---|---|---|
| r6b | 3 columns, the middle cell taller than a page | all three start on page 1, the middle carries on | moved to page 2 and clipped |
| r6d | as r6b, the right cell longest | the right cell makes a third piece | clipped |
| r7b | a row set to avoid, taller than a page | moved once, then split | clipped |
| s40/s54 | a row (no avoid) that fits a page | split in place if about two lines fit, otherwise moved | moved whole |
| q4a | an image 1100pt tall in a cell | the row moves to page 2 and the image is sliced across pages 2 and 3 | moved, image clipped |
| q4b | the same image in a div | sliced across pages 2 and 3 | runs off page 2 |
| q4c | a cell starting with a 500pt image, with room for text only | the whole row moves | the whole row moves |
| ct1 | `display: table-cell` divs, the middle one taller than a page | the same as a table | 32 blank pages, then clipped |
| ct2 | the same, fits a fresh page | split in place | moved whole |
| ct3 | `display: table-cell` divs with no table or row around them | side by side in an anonymous table | stacked one under the other |
| g1 | a grid item taller than a page | the same as a table | moved and clipped, 31 lines lost |
| g2 | a grid item that fits a fresh page | split in place | moved whole |
| rs1 | a rowspan=2 cell taller than a page | splits, and row B lands partway down page 2 | blank page, clipped, row B lost |
| rs2 | a rowspan=3 cell that fits a fresh page | split in place | moved whole |
| rs3 | a tall cell in the second row of a rowspan group | splits | clipped |
| rs4 | as rs2, with the rows set to avoid | the group moves whole | the group moves whole |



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

## What Phase 0 found about the engine (verified in the code)

Going back to an earlier page is not possible in the engine as it stands:

- **Only one page is current, and it only moves forward.** `PDFLayoutDocument.CurrentPage` has a protected setter and is only changed by `BeginNewPage`. Almost every layout engine finds where to add content with `DocumentLayout.CurrentPage.LastOpenBlock()` (LayoutEngineBase about 11 times, and Text, Table, List, FlexBox, Panel, Input, FlexGrid).
- **Moving to a new page closes the old one.** `LayoutEnginePage.MoveToNextPage` closes every open region and block on the page, adds their sizes to their parents, and calls `lastpage.Close()`. Closing a block shrinks it to its content and fixes its height. `PDFLayoutPage.BeginNewBlock` throws on a closed page, and `LastOpenBlock` returns null.
- **Overflow always creates a page after the last one.** A cell on page 1 that overflowed would create page 4, not move into the existing piece on page 2.
- **Links and form fields are registered on the current page** (`Link.cs` about lines 281 to 419, `LayoutEngineInput`, `IconAttachment`). A link laid out on page 1 while page 3 is current would be written to neither page, so it would be lost. Named destinations, outlines and page numbers are fine, because their pages are worked out from where the content finally sits. A `<page-number>` is first measured with the current page's number, then corrected.
- **Counters** belong to the component tree, not the page, so laying the cells out one by one keeps them in order.

### Design options for Phase 3

**A. Re-enterable pages (recommended).** This is Richard's model, built properly. The engine gets a small new capability: make an earlier page current again, reopen the page, table, row and cell blocks on the path to the row's piece, lay out, then close them and return to the latest page. In split mode, the table engine sends a cell's overflow into the next existing piece instead of making a new page.
- Everything inside a cell (lines, images, avoid blocks, nested tables, lists, flex, floats) then breaks with the engine's own logic, unchanged.
- Links, form fields and page numbers are right automatically, because `CurrentPage` really is the page being laid out.
- It's general: footnotes, column balancing and floats that span pages could use the same capability later.
- Cost: it touches the core assumption that closed pages stay closed. It goes in as its own step (3a) with its own tests, before the table uses it.

**B. Lay the row out tall, then slice it.** Lay each cell out in one region with no height limit, then move the lines and items past each page edge into continuation pieces.
- Its risk is confined to the table engine.
- Cost: it reimplements breaking (lines, avoid blocks, nested tables, lists, flex, floats) in a second place, which will drift from the real one. Links would have to be moved between pages by hand, and blocks that cross a page edge would need splitting recursively.

A is the better engine. B is a patch that would have to be rewritten each time breaking changes.

### Other constraints to keep in mind

- **Measuring passes.** A row never splits while `Context.IsMeasuring` is set: shrink-to-fit, flex content measuring and inline-block tables.
- **Other engines.** `LayoutEngineCSSTable` and `LayoutEngineFlexGrid` inherit from `LayoutEngineTable`, so CSS tables and grid get the same behaviour.
- **Columns.** In a multi-column region, the "next page" may be the next column.
- **Final table sizing.** Only the last grid's height is added to the table's parent (`LayoutEngineTable` about line 1510), and `RowReference.Block` holds one block per row. A split row has one block per piece.
- **Speed.** A row is laid out twice only when it doesn't fit.
- **Seen in passing:** `CloseCurrentBlockAndStartNewInRegion` takes `margins.Top + margins.Right` off the height where it means `Top + Bottom`.

## Baseline: Scryber 9.11.0 against Chrome

The cases and the Chrome references are in the repo:
- Cases: `Content/HTML/TableSplit/<group>/<name>.html`, with a `.json` model for the bound ones.
- References: `Content/HTML/TableSplit/Chrome/<name>.json`, holding every line of text with its page and position.
- Scripts: `Plans/chrome/make_cases.py` writes the cases, and `Plans/chrome/print_chrome.py` prints the references. Chrome is given `chrome-defaults.css` (Scryber's defaults: border-box, rows set to avoid).

The 162 cases include 148 with a Chrome reference. On 9.11.0:

| Result | Cases |
|---|---|
| Nothing lost | 37 |
| Content lost (a numbered line or word in Chrome is missing) | 94 |
| Runaway: 3 or more blank pages (every tall CSS-table case, and the avoid blocks) | 15 |
| Throws an exception (TableSplit_77, TableSplit_95) | 2 |

CSSTableSplit_10 produced 94 pages, and CSSTableSplit_13 produced 65.

## Checklist

### Phase 0: groundwork

- [x] Build the Chrome references for every test, with the generator and print scripts in `Plans/chrome/` (162 cases, 148 references).
- [x] Find out how page numbers, counters, links and artefacts get their page (see "What Phase 0 found").
- [x] Check whether pages stay open. They don't; see "What Phase 0 found".
- [x] Baseline 9.11.0 against Chrome (see the table above).
- [x] Decide the open questions (26 Nov, see Decisions).
- [x] Check images, `display: table-cell`, grid and rowspan in Chrome (the table above).
- [x] `break-inside: initial` now reads as `auto` (f4aecf13).
- [x] Confirm C1/C2 for CSS tables and grid (26 Nov: yes, as Scryber does today).
- [x] Find why the rows above move with a row: not a bug, the first row doesn't fit (bug 8).

### Phase 1: never silent (done 26 Nov)

- [x] Every warning that content is clipped or not laid out is written once per block, under its own trace log category, **"Layout Lost Content"** (`LayoutEngineBase.LostContentLogCategory`), naming the element and, for a row, its number and table. They are written:
  - where a clipped block lets content carry on past its edge (`LogContentClipped`, and the text engine's own clipped check);
  - where `MoveToNextRegion` gives up (a fixed height, a positioned region, a block that can't move);
  - where text layout stops;
  - where a table row is still taller than the space after moving;
  - where an avoid table stops.
- [x] **Move once, then split** (rule B2 for blocks, done early): a block that should not break, but is already the first thing on its page or column, splits there instead of moving again. This fixes the runaways of Avoid_02, 03, 04, 07 and 08, which now match Chrome.
- [x] **Tables:** a table-engine row already at the top of its page is clipped in place (warned) instead of moving again, in both the base engine and `DoLayoutTableRow`. This fixes the CSS-table runaways (bug 4).
- [x] Rows are kept together (`OverflowSplit.Never`) whatever their `break-inside`, until Phase 3. `auto` rows used to lose the rest of their cells (bug 9); now a row that fits a page moves there whole.
- [x] Tests: `TableSplit_Tests` N1 to N4, plus N5 (every case: anything Chrome shows that Scryber doesn't is reported) and N6 (every case: no runaway pages); `AvoidBreak_Tests` 01 to 08. The shared case runner is `TableSplitCases.cs`.

On 9.11.0 against Chrome, before and after Phase 1:

| Result | 9.11.0 | Phase 1 | Phase 2 | Phase 3 |
|---|---|---|---|---|
| Nothing lost | 37 | 49 | 52 (of 150: Avoid_05, plus the new Avoid_09 and 10) | 98 (of 152) |
| Content lost, with a warning | 3 | 98 | 97 | 53 |
| Content lost, without a warning | 90 | 0 | 0 | 0 |
| Runaway pages | 16 | 0 | 0 | 0 |
| Throws | 2 | 1 (TableSplit_77, Phase 3) | 1 (TableSplit_77) | 1 (TableSplit_77) |

Inline-block tables (26 Nov): an inline-block holding a table (or CSS table or grid), alone on its line and with no set width or height, is laid out as a block, so the table splits (`LayoutEngineBase.LayoutInlineBlockAsBlock`; TableSplit_95, `InlineBlockTable_Tests`). Other inline-blocks are unchanged: knowing whether one is taller than the page would need a measuring pass first.

After the rowspan move (26 Nov): 144 of 152 lose nothing, none throws, none runs away. Left: TableSplit_94 (absolute, by design), 95 (inline-block table), 98 (named page, set aside); TableSplit_76, 87, RowspanSplit_19, GridSplit_20 (column widths wrap the text differently), 64 (a float Chrome reads as one word).

Before it: 140 of 152 lose nothing, none throws, none runs away. The 12 left: RowspanSplit_05, 06 (O4 for a later row), 08 (chained); TableSplit_94, 95, 98 (positioned, inline-block, smaller named page); and text Scryber lays out but wraps differently because of column widths (TableSplit_76, 87, RowspanSplit_19, GridSplit_20), the caption (89) and a float read as one word by Chrome (64).

Of the 53 still losing content after phase 3 (all reported): 13 CSS tables, 17 grids, 13 rowspan groups and 9 nested tables (phase 4); TableSplit_94 (a table in an absolutely positioned block, which Scryber never lets overflow), 95 (an inline-block table, measured only) and 98 (a named page of a smaller size mid-row); and the known gaps below.

Seen along the way, for later phases:
- ~~Avoid_02 puts one line more than Chrome on the page it moves to~~ Fixed in Phase 2: `PDFLayoutBlock.ResetAvailableHeight` now takes the padding off its columns, as `InitRegions` does.
- ~~Avoid_05 stops at the page bottom~~ Fixed in Phase 2.
- With `border-collapse: collapse`, Chrome counts the shared border in each row's height (1pt here) and Scryber doesn't, so Scryber fits a row or two more per page in long tables (Avoid_05: 39 against 37). A border-model parity bug, separate from splitting; fixing it moves page breaks in existing tables. Avoid_05 and Avoid_09 check pages, not rows, because of it.
- ~~`<caption>` is not supported~~ Supported 26 Nov (`HTMLTableCaption`, `LayoutEngineTable_Caption.cs`): a block just above the table, as wide as the table, centred by default, holding any content. A table with no set width is laid out first in the full width, so its caption is too; the table is then made at least as wide as the caption's content, and the caption takes the table's final width, its content moved to keep its alignment. Not yet: `caption-side: bottom` (no parser), and a caption is left behind if the table's first row moves to the next page. Tests: `CaptionLayout_Tests` 01 to 06; TableSplit_89 matches Chrome.
- Scryber shares a 100% table's width equally between its columns; Chrome's automatic layout gives long text most of it (TableSplit_87 takes 6 pages to Chrome's 3).
- A row that moves whole onto a smaller page (a named page in landscape) cannot fit what it already laid out; the rest is cut off and reported (TableSplit_98). Chrome starts the named page first, so the row never moves there part-laid-out.
- The Tidewell repros set no font size. Scryber's default text is 16pt where Chrome's is 16px (12pt), so they use more pages than Chrome, for that reason only. Separate from this work.
- Scryber ignores `height` on a `<tr>` ("unsupported ... style items ... on a table row"). Chrome treats it as a minimum. The explicit-height cases put the height on the cell instead.
- `display: table-header-group` and `table-footer-group` aren't supported ("display could not be set"), so CSSTableSplit_10 and 11 have no repeating group. That's a feature gap, separate from this work.
- CSSTableSplit_14: the cells beside a nested table that overflows are drawn on the last page, on top of "After the table" (Phase 3).

### Phase 2: avoid falls back to a split (about 1 day)

- [x] `LayoutEngineBase.MoveToNextRegion`, where `OverflowSplit.Never` moves the block: move once, and if the block is already at the top of a fresh region, split it (done in Phase 1).
- [x] Avoid_02: a moved block's available height should allow for its bottom padding and border (`PDFLayoutBlock.ResetAvailableHeight`).
- [x] Table: `CanSplitTable` / `MoveFullTableToNextRegion` get the same move-once rule. An avoid table moves once; if it has moved already, or starts at the top of a page, it splits between rows from then on (`_splitDespiteAvoid`, which also marks each continuation table block splittable).
- [x] A table inside an avoid block (Tidewell c2e) moves with its block instead of splitting into a block that has moved away (`HasAvoidAncestorThatWouldMove`). Before, it wrote its header into a closed block ("no open region") and lost a row.
- [x] Repeat the Tidewell repros c2c, c2e and c2f, and compare them with Chrome: each moves once and splits, nothing lost, no errors.
- [x] Write tests Avoid_01 to Avoid_10 (09 and 10 are a table in an avoid block, taller than a page and fitting).

### Phase 3: splitting rows (6 to 9 days, with option A)

- [x] **3a. Re-enterable pages:** make an earlier page current, reopen its blocks on the row's path, lay out, and close again and return. Give it unit tests of its own, outside tables.
  - `PDFLayoutDocument.ReEnter(block)` returns a `PDFLayoutReEntry`; `Return()` (or `Dispose`) closes it. Re-entries stack and must be returned from in reverse order (`IsReEntered`, `CurrentReEntry`).
  - Only the last block on a page (and the blocks it is in, up to the page's content block) can be re-entered, so layout carries on where `LastOpenBlock` looks. Anything else throws.
  - A block records its open size when it closes (`RecordOpenSizes`), and `ReOpenForLayout` gives it back. Each re-opened block's closed height comes off its parent region, and its new height goes back on when it closes again; a round trip changes nothing (ReEnter_02).
  - While re-entered, `LayoutEnginePage.MoveToNextPage` refuses to add a page: it would land after the last page, out of order. The table's split mode will send overflow into the next piece instead; anything else that overflows is reported as lost (ReEnter_04).
  - Tests: `ReEnterPage_Tests` 01 to 06, using a test panel that holds a child back and lays it out on page 1 after reaching page 2.
- [x] **3b.** Link and form-field registration works on a re-entered page (ReEnter_06 for links; fields use the same `CurrentPage`). Page numbers too (ReEnter_05). TableSplit_63 checks it inside a table once rows split.

Done 26 Nov (`LayoutEngineTable_RowSplit.cs`). How it works, as built - it differs from the first plan in one place: there is no first layout to discard. The first piece is given the space left on the page from the start, so a cell that does not fit overflows during its own layout, and the overflow is taken there.

- [x] The table engine reads the row's `break-inside` (R and A rules): `RowSplitState.AllowSplitInPlace` for `auto`; avoid rows move whole once (`MoveSplitRowWhole`), then split.
- [x] Split mode in `DoLayoutTableRow`: a row that can split (`CanSplitRow`) gets the space left as its height, and its pieces are kept in `RowSplitState.Pieces`.
- [x] The hook: `LayoutEngineBase.TryContinueInNextPiece`, called from the overflow walk on the engine that owns each block, before the block is moved or split. The table takes the overflow at its row piece, closes the cell's blocks, moves to the next piece (re-entering its page, or creating it on a new page with the header rows repeated - `CreateNextRowPiece`), and starts the cell's blocks again in the same column.
- [x] Each following cell goes back to the first piece (`BeginSplitRowCell`), re-entering its page.
- [x] Final heights (`EndRowSplit`): every piece but the last fills to the bottom of its page; the last is as tall as its tallest cell; a cell that ended early gets an empty part, with its borders and background, in each later piece (`AddEmptyCellParts`).
- [x] Header rows repeat above every piece; footer rows come after the last (TableSplit_17, 18).
- [x] Cells in a splitting row do not clip (`LayoutEngineTableCell.ContinuesAcrossRowPieces`, through a new `AdjustPositionOptions` on the engines, which also applies to continuation blocks). Position options from a full style are cached and shared, so they are cloned, never changed.
- [x] Content that does not fit even an empty piece (a line or image taller than a page) is clipped and reported, not carried into empty piece after empty piece (TableSplit_46, rule I).
- [x] An avoid table that has moved once (or starts at the top of a page) lets its rows split.
- [x] Re-entering a block never leaves it smaller than it was (`PDFLayoutDocument.Return`): a table grid's block is sized by the table, not its region, and shrank to nothing inside a div (TableSplit_100, 101; ReEnter_07).
- [x] Padding at a break: **decided 26 Nov, keep Scryber's way.** A split cell keeps its bottom padding and border in each piece (Chrome slices them off), so a piece can hold a line fewer than Chrome's. Richard: it's better this way.
- [ ] TableSplit_77 still throws (a nested table with images; phase 4). TableSplit_95 no longer throws, but an inline-block table is only measured, never split (reported).
- [x] Tests: `TableRowSplit_Tests` (01: 68 cases match Chrome line for line; 02: 26 more lose nothing and have the same page count; 03: empty cell parts), `ReEnterPage_Tests` 07, cases TableSplit_100 and 101. N5 and N6 run over every case.

Not split yet - kept together as before, and phase 4: rows with an explicit height, rowspan groups, nested tables (either side), CSS tables and grids, tables that clip.

### Phase 4: harder cases (2 to 3 days)

- [x] CSS grid and `display: table`, rules C1 and C2: both engines split rows (`RowAllowsSplitInPlace`: a table-row div's own `break-inside`, or every grid item set to `auto`).
- [x] Clipping in split cells: the clip checks pass over a cell in a splitting row unless the content is in a fixed-height block inside it, which the cell still clips as before (`LayoutEngineBase.FindClippedOrVisibleBlock`, shared by the text and base engines, and `GetClippingBlock`).
- [x] Nested tables that split inside a split cell, at two levels (and three, mechanically): the inner table's overflow travels up to the outer row piece. When a block the table is in should move whole, the row's hook steps aside. Table-row columns are cells, not flowing columns (`IsFirstInItsPageOrColumn`, `HasAvoidAncestorThatWouldMove`); a row is first in its table if only repeated header rows are above it.
- [x] Rowspan groups, rules O1 to O3 and O4 for the first row: the group's first row splits like any other, the spanning cell carries on across its pieces, and runs on from the last piece alongside the group's other rows (`AdjustRowspanCellHeights`). The group's rows are not moved as a group once its first row has split. Scryber still puts the spanning cell's height in the first row; Chrome shares it among the spanned rows, so row B can be a page later than Chrome's.
- [x] O4 for a later row of a group, and chained rowspans (decided 26 Nov: the full move). A row in a group can split: when it first overflows, the group's rows above it (just above, in the same grid) move with it, whole, to the next page (`MoveSplitRowWhole`), and header rows left alone behind a group are hidden, as `MovePreviousRows` does. If the group cannot move (its first row has split or is at the top of the page, or the group is not together in this grid) the row splits where it is. The spanning cell runs to the bottom of the split row's first piece, has a part in each later piece, and runs on from the last beside the rows below (`AdjustRowspanCellHeights`, `GetSpanPart`). RowspanSplit_05, 06 and 08 lose nothing.
- [x] Images taller than a page (rule I): **decided 26 Nov, never slice them as Chrome does.** At the top of an empty region at the top of its page, column or row piece - where moving on cannot help - an image whose height is not set is made smaller to fit, keeping its proportions (with a trace message); one whose height is set keeps it, and is clipped and reported (`LayoutEngineBase.FitImageToPage`). Anywhere else it moves on as before, and again if it moved with content above it. This applies to images anywhere, not only in tables. Tests: `ImageFit_Tests` 01 to 07 (cases in `Content/HTML/TableSplit/ImageFit`, no Chrome references - Chrome slices).
- [x] `vertical-align: middle` in a split cell (TableSplit_60) matches Chrome; RowspanSplit_17 too.
- [x] Tests: `TableRowSplit_Tests` lists now 82 exact and 52 nothing-lost cases, across tables, CSS tables, grids, nested tables and rowspans.

### Phase 5: release

- [x] Full suite green: 4,739 tests, 0 failed (26 Nov, master with fix/first-glyph-bearing and this branch merged). Every TableSplit, Avoid, ImageFit, caption and inline-block case is a test; 145 of the 152 cases with a Chrome reference lose nothing.
- [x] Versions: Scryber.Core.OpenType, Scryber.Core and Scryber.Core.Mvc 9.12.0-beta.1, with release notes (OpenType 21aa661, Core dce6b8a9 and 40c67744). Packed and checked from a local feed with a NuGet-only harness.
- [x] Changelog entry: PaperworkDayDocs 4adcabf (9.12.0-beta.1, layout change noted: page counts can grow, lines 0.5 to 2pt wider).
- [x] Published to NuGet 26 Nov 2026 - OpenType, Core, Mvc 9.12.0-beta.1, on Richard's go.
- [x] Released 9.12.0 to NuGet 30 Nov 2026 (same code as the beta), with Help approved by Richard.
- [x] Help: `break-inside` / `page-break-inside` on `tr` and the default, `<caption>`, images taller than a page, the Layout Lost Content trace category - written by Documentation (PaperworkDayDocs 94e1349), engine-checked, approved by Richard 30 Nov.
- [ ] Tell the Product Owner, so "what's changed" gets its line.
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
| 06 | MovedRow_RowsAboveStay | rule P: r3, r3d and r3g leave the rows above on page 1 |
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
| 28 | AutoRow_MinimumIsFirstLineOfEachCell | checks the A1 boundary, including a cell that starts with an image (q4c) |
| 29 | MixedAutoAndAvoidRows | each row follows its own setting |

### D. Mixed media cells (TableSplit_30 to 39)

| # | Test | Expect |
|---|---|---|
| 30 | ImageInCell_NotSliced | an image that doesn't fit the piece moves whole to the next piece |
| 31 | ImageTallerThanPage_InCell | rule I: moves once, then sliced across pages like Chrome (q4a); clipped with a warning until phase 4 |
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
| 81 | RowspanGroupTallerThanPage | see group O |
| 82 | RowspanIntoTallRow | see group O |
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

### L. Divs with display: table, table-row and table-cell (CSSTableSplit_01 to 20)

These check that CSS tables flow the same way as `<table>` (rules C1 and C2).

| # | Test | Expect |
|---|---|---|
| 01 | RowFitsSpaceLeft | R1 |
| 02 | RowFitsFreshPage_MovesWhole | C1/R2 (Chrome ct2 splits in place) |
| 03 | TallCell_MovesOnceThenSplits | R3, Chrome ct1. Today: 32 blank pages, then clipped |
| 04 | ThreeCellsMiddleTall | the same pieces as TableSplit_11 |
| 05 | RightCellRunsLongest | the same pieces as TableSplit_12 |
| 06 | AutoRow_SplitsInPlace | A1, `break-inside: auto` on the row div |
| 07 | AvoidOnTableDiv | B1/B2 for the `display: table` div |
| 08 | LoneCellDivs_NoTableAround_StillStack | ct3: Scryber's stacking is kept, so existing layouts don't change |
| 09 | CellDivsWithoutRowDiv | the cells sit inside `display: table`, with no row |
| 10 | HeaderGroupDivRepeats | `display: table-header-group` repeats above every piece |
| 11 | FooterGroupDivAtEnd | `display: table-footer-group` |
| 12 | CellDivWithImage | rule I |
| 13 | CellDivWithInnerBlocks | the split falls between blocks; avoid blocks move |
| 14 | CellDivWithNestedTable | a real `<table>` inside a cell div splits |
| 15 | CellDivLargeFont | breaks fall on line boundaries |
| 16 | CellDivBordersAndBackground | sliced and painted on every piece |
| 17 | BorderCollapseOnTableDiv | both border models |
| 18 | PageNumberInCellDiv | the right page (risk 1) |
| 19 | CellDivInsideFlex | a CSS table inside a flex item |
| 20 | MixedTableAndCellDivs | `<table>` rows and table-cell divs nested in each other |

### M. CSS grid (GridSplit_01 to 20)

The grid reuses the table engine (`LayoutEngineFlexGrid`), so it gets the same rules (C1 and C2).

| # | Test | Expect |
|---|---|---|
| 01 | GridRowFitsSpaceLeft | R1 |
| 02 | GridRowFitsFreshPage_MovesWhole | C1/R2 (Chrome g2 splits in place) |
| 03 | GridItemTallerThanPage_MovesOnceThenSplits | R3, Chrome g1. Today: 31 lines lost |
| 04 | ThreeColumnsMiddleTall | the same pieces as TableSplit_11 |
| 05 | RightItemRunsLongest | the same pieces as TableSplit_12 |
| 06 | GridItemsAuto_SplitInPlace | C2: every item in the row is set to auto |
| 07 | OneItemAvoid_RowKeptTogether | C2: one avoid item keeps its row together |
| 08 | ItemSpanningTwoRows_Tall | `grid-row: span 2`, rules O1 to O4 for grid |
| 09 | ItemSpanningColumns_Tall | `grid-column: span 2` |
| 10 | ExplicitRowTracks | a fixed `grid-template-rows` height clips, with a warning |
| 11 | RowGapKeptAcrossPieces | `row-gap` above the next row, not at the top of a piece |
| 12 | AutoFillColumnsSameOnEveryPiece | `repeat(auto-fill, ...)` columns the same on every page |
| 13 | GridItemWithImage | rule I |
| 14 | GridItemWithNestedTable | the nested table splits |
| 15 | GridItemWithInnerBlocksAvoid | avoid blocks move to the next piece |
| 16 | GridItemLargeFont | breaks fall on line boundaries |
| 17 | AlignItemsInSplitRow | `align-items: center` / `end` in a split row, following Chrome |
| 18 | GridInsideTableCell_Tall | a grid inside a splitting table cell |
| 19 | NamedAreasTallArea | `grid-template-areas` with one tall area |
| 20 | GridItemsFromEach | grid items from `{{#each}}`, one tall |

### O. Overflowing rowspans (RowspanSplit_01 to 20)

| # | Test | Expect |
|---|---|---|
| 01 | GroupFitsSpaceLeft | O1, unchanged |
| 02 | GroupFitsFreshPage_MovesWhole | O2, Chrome rs2 and rs4 |
| 03 | SpanCellTallerThanPage_NoRowLost | O3, Chrome rs1. Today: blank page, and row B is lost |
| 04 | SpannedRowsShareTheExtraHeight | O3: where row B lands, compared with Chrome rs1 |
| 05 | TallCellInSecondRowOfGroup | O4, Chrome rs3 |
| 06 | Rowspan3_MiddleRowTall | O4 for the middle row |
| 07 | GroupSpansThreePages | the spanning cell in three pieces |
| 08 | ChainedRowspans | one rowspan starting inside another (the `GetRowspanGroupStart` TODO) |
| 09 | GroupStartsNearPageBottom | only the first line fits |
| 10 | RowspanWithColspan | a cell spanning rows and columns |
| 11 | GroupFirstInTable_HeaderRepeats | thead above every piece |
| 12 | GroupLastInTable_FooterAfter | tfoot after the last piece |
| 13 | GroupRowsAuto | auto rows inside a group split in place |
| 14 | GroupRowsAvoid_MovesWhole | the rs4 rule |
| 15 | SpanCellWithImage | rule I in a spanning cell |
| 16 | SpanCellWithNestedTable | a nested table in a spanning cell splits |
| 17 | SpanCellVerticalAlignMiddle | following Chrome |
| 18 | GroupAfterSplitRow | a rowspan group directly after a split row |
| 19 | GroupFromEach | rows from `{{#each}}` with a rowspan |
| 20 | RowAboveGroupStays | rule P still holds next to a group |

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

That makes 170 tests:

- groups A to K: 110 (9 + 10 + 10 + 10 + 10 + 15 + 10 + 10 + 10 + 8 + 4)
- groups L, M and O: 60 (20 each)

## Decisions (26 Nov 2026)

1. **The row above moving too** is not intentional; it may be left over from the rowspan work. A moved row must not take the row above with it (rule P, test 06, bug 8).
2. **Orphans.** If `orphans` and `widows` are added (issue #127), tables obey them too. Until then, the A1 minimum is the first line of every cell.
3. **`break-inside: initial`** now reads as `auto`. Done in f4aecf13.
4. **Images taller than a page.** Chrome moves the row, then slices the image across the pages without scaling it (q4a in a cell, q4b in a div). Scryber follows that: rule I, with a warning until slicing is built.
5. **C1/C2.** CSS-table rows and grid rows stay together by default, as Scryber does today, and `break-inside: auto` lets them split.
6. **ct3.** Making sibling `display: table-cell` divs with no table around them act as a row (Chrome's anonymous table) would be good, but not if it breaks existing layouts. They keep stacking in this work. If it's built later, it has to be opt-in. It is not part of this branch.
