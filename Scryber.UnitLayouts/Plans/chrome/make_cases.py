#!/usr/bin/env python3
"""
Writes the HTML test cases for the table-row split work (see ../TableRowSplit.md).

Each case becomes Content/HTML/TableSplit/<Group>/<Name>.html. The same file is the input
for the Scryber unit test and for the Chrome reference (print_chrome.sh), so the two always
lay out the same markup. A manifest (Content/HTML/TableSplit/manifest.json) lists every case,
whether Chrome is a fair reference for it, and why not when it isn't.

The markup avoids the known, deliberate differences between Scryber and Chrome so that
positions can be compared:
- no vertical margins on blocks (Scryber doesn't collapse margins): text is in divs,
  spacing comes from padding;
- an explicit line-height, so both engines use the same line pitch;
- Chrome is given chrome-defaults.css, which sets what Scryber does by default:
  border-box sizing, no body margin (in Scryber the body's margins are the page margins,
  so the cases leave body margins alone), and break-inside: avoid on table rows, CSS-table
  rows and grid items.

Run from anywhere: python3 make_cases.py
"""
import json, os, html

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", "..", "Content", "HTML", "TableSplit"))
IMG = "../../../Images/assembly.jpg"      # relative to Content/HTML/TableSplit/<Group>/
SVGIMG = "../../../Images/Chart.svg"

LINES_PER_PAGE = 57  # A4, 20pt margins, 14pt line pitch: 802 / 14

BASE_CSS = """@page { size: A4; margin: 20pt; }
body { font-family: Helvetica; font-size: 12pt; line-height: 14pt; }
table { width: 100%; border-collapse: collapse; border-spacing: 0; }
td { border: 1pt solid #999; padding: 3pt; vertical-align: top; }
thead td { background-color: #ddd; }
tfoot td { background-color: #eee; }
.t { display: table; width: 100%; border-collapse: collapse; }
.r { display: table-row; }
.c { display: table-cell; border: 1pt solid #999; padding: 3pt; vertical-align: top; }
.hg { display: table-header-group; }
.fg { display: table-footer-group; }
.g { display: grid; grid-template-columns: 1fr 1fr 1fr; }
.g > div { border: 1pt solid #999; padding: 3pt; }
.box { border: 1pt solid #369; padding: 4pt; background-color: #eef; }
.avoid { break-inside: avoid; }
.auto { break-inside: auto; }
"""

cases = []


def L(prefix, n, start=1):
    return "<br/>".join(f"{prefix} {i}" for i in range(start, start + n))


def intro(n):
    """n lines of filler above the table, to leave a known amount of room on page 1."""
    return f'<div class="intro">{L("Intro", n)}</div>' if n > 0 else ""


def row(*cells, attrs=""):
    a = f" {attrs}" if attrs else ""
    return f"<tr{a}>" + "".join(c if c.startswith("<td") else f"<td>{c}</td>" for c in cells) + "</tr>"


def table(rows, head=None, foot=None, attrs=""):
    a = f" {attrs}" if attrs else ""
    h = f"<thead>{head}</thead>" if head else ""
    f = f"<tfoot>{foot}</tfoot>" if foot else ""
    return f"<table{a}>{h}{f}<tbody>{''.join(rows)}</tbody></table>"


HEAD3 = row("H1", "H2", "H3")
ABOVE3 = row("Above a", "b", "c")
AFTER3 = row("Row after", "x", "y")
AFTER = '<div class="after">After the table</div>'


def add(group, name, body, css="", chrome=True, why="", title=None):
    cases.append(dict(group=group, name=name, body=body, css=css, chrome=chrome, why=why))


def three(l, m, r, attrs=""):
    """Above row, a 3-column row of l/m/r lines, and a row after."""
    return [ABOVE3, row(L("Left", l), L("Mid", m), L("Right", r), attrs=attrs), AFTER3]


# ---------------------------------------------------------------- A. unchanged behaviour
G = "TableSplit"
add(G, "TableSplit_01_RowFitsSpaceLeft", intro(10) + table(three(3, 10, 4), HEAD3) + AFTER)
add(G, "TableSplit_02_RowFitsFreshPage_MovesWhole", intro(40) + table(three(5, 40, 8), HEAD3) + AFTER)
add(G, "TableSplit_03_MovedRow_HeaderRepeats", intro(45) + table(three(5, 30, 8), HEAD3) + AFTER)
add(G, "TableSplit_04_ManySmallRows_Paginate",
    table([row(f"Row {i}", f"b{i}", f"c{i}") for i in range(1, 201)], HEAD3) + AFTER)
add(G, "TableSplit_05_TableAvoid_FitsFreshPage_MovesWhole",
    intro(40) + table([row(f"Row {i}", "b", "c") for i in range(1, 31)], HEAD3, attrs='class="avoid"') + AFTER)
add(G, "TableSplit_06_MovedRow_RowsAboveStay",
    intro(30) + table([row("Row X", "x", "x"), row("Row Y", "y", "y"), row("Row A", "a", "a"),
                       row(L("Mid", 30), "beside", "c"), row("Row C", "c", "c")]) + AFTER)
add(G, "TableSplit_07_RowJustFitsExactly",
    intro(40) + table([row(L("Fit", 15), "b", "c")]) + AFTER,
    why="The exact boundary depends on line metrics; compare the page of the row, not its position")
add(G, "TableSplit_08_RowOnePointTooTall_Moves",
    intro(40) + table([row(L("Fit", 16), "b", "c")]) + AFTER)
add(G, "TableSplit_09_FooterRowsStillAtEnd",
    table([row(f"Row {i}", "b", "c") for i in range(1, 81)], HEAD3, row("F1", "F2", "F3")) + AFTER)

# ---------------------------------------------------------------- B. tall rows, default avoid
add(G, "TableSplit_10_OneCellTallerThanPage_MovesOnceThenSplits", intro(40) + table([ABOVE3, row(L("Tall", 90), "b", "c"), AFTER3]) + AFTER)
add(G, "TableSplit_11_ThreeColumns_MiddleTall", intro(40) + table(three(5, 90, 8), HEAD3) + AFTER)
add(G, "TableSplit_12_ThreeColumns_RightRunsLongest", intro(40) + table(three(5, 90, 130), HEAD3) + AFTER)
add(G, "TableSplit_13_TwoTallCells_LastPieceIsTallest", intro(10) + table(three(70, 100, 3), HEAD3) + AFTER)
add(G, "TableSplit_14_RowSpansThreePages", intro(20) + table(three(5, 160, 8), HEAD3) + AFTER)
add(G, "TableSplit_15_TallRowAtTopOfPage_SplitsInPlace", table([row(L("Left", 5), L("Mid", 90), L("Right", 8)), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_16_NextRowStartsAfterLastPiece", intro(10) + table(three(5, 70, 8) + [row("Row two", "x", "y"), row("Row three", "x", "y")], HEAD3) + AFTER)
add(G, "TableSplit_17_HeaderRepeatsAboveEveryPiece", intro(10) + table(three(5, 150, 8), row("H1", "H2", "H3") + row("Sub 1", "Sub 2", "Sub 3")) + AFTER)
add(G, "TableSplit_18_FooterAfterLastPiece", intro(10) + table(three(5, 90, 8), HEAD3, row("F1", "F2", "F3")) + AFTER)
add(G, "TableSplit_19_FirstRowTall_HeaderNotLeftAlone", intro(52) + table([row(L("Left", 5), L("Mid", 90), L("Right", 8)), AFTER3], HEAD3) + AFTER)

# ---------------------------------------------------------------- C. break-inside: auto rows
add(G, "TableSplit_20_AutoRow_SplitsInPlace", intro(40) + table(three(5, 40, 8, 'class="auto"'), HEAD3) + AFTER)
add(G, "TableSplit_21_AutoRow_TooLittleRoom_Moves", intro(54) + table(three(5, 40, 8, 'class="auto"'), HEAD3) + AFTER)
add(G, "TableSplit_22_AutoRow_PageBreakInsideAlias", intro(40) + table(three(5, 40, 8, 'style="page-break-inside: auto"'), HEAD3) + AFTER)
add(G, "TableSplit_23_AutoRow_FitsSpaceLeft_Unchanged", intro(10) + table(three(5, 20, 8, 'class="auto"'), HEAD3) + AFTER)
add(G, "TableSplit_24_AutoRow_FromClass", intro(40) + table(three(5, 40, 8, 'class="split-me"'), HEAD3) + AFTER, css=".split-me { break-inside: auto; }")
add(G, "TableSplit_25_AutoRow_BoundExpression", intro(40) + table(three(5, 40, 8, 'style="break-inside: {{model.split}}"'), HEAD3) + AFTER,
    why="Bound value: Chrome gets the same row with break-inside: auto set directly (print_chrome.sh substitutes the model)")
add(G, "TableSplit_26_AutoOnTable_RowsStillAvoid", intro(40) + table(three(5, 40, 8), HEAD3, attrs='class="auto"') + AFTER)
add(G, "TableSplit_27_AvoidOnTable_AutoRows", intro(40) + table([row(f"Row {i}", "b", "c", attrs='class="auto"') for i in range(1, 30)] + [row(L("Left", 5), L("Mid", 70), "c", attrs='class="auto"')], HEAD3, attrs='class="avoid"') + AFTER)
add(G, "TableSplit_28_AutoRow_MinimumIsFirstLineOfEachCell",
    intro(50) + table([ABOVE3, row(L("Left", 3), f'Mid<br/><img src="{IMG}" style="height: 300pt; width: 150pt;"/>', L("Right", 3), attrs='class="auto"'), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_29_MixedAutoAndAvoidRows", intro(30) + table([ABOVE3, row(L("Auto", 40), "b", "c", attrs='class="auto"'), row(L("Avoid", 40), "b", "c"), AFTER3], HEAD3) + AFTER)

# ---------------------------------------------------------------- D. mixed media
img = lambda h, w=200: f'<img src="{IMG}" style="height: {h}pt; width: {w}pt;"/>'
add(G, "TableSplit_30_ImageInCell_NotSliced", intro(10) + table([ABOVE3, row(L("Text", 30) + "<br/>" + img(400) + "<br/>" + L("More", 5), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_31_ImageTallerThanPage_InCell", intro(40) + table([row("Left", img(1100), "Right"), AFTER3]) + AFTER)
add(G, "TableSplit_32_SvgInCell_NotSliced", intro(10) + table([ABOVE3, row(L("Text", 30) + f'<br/><svg xmlns="http://www.w3.org/2000/svg" width="200pt" height="400pt" viewBox="0 0 200 400"><rect x="0" y="0" width="200" height="400" fill="#369"/></svg><br/>' + L("More", 5), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_33_TextImageText_OrderKept", intro(10) + table([row(L("Before", 25) + "<br/>" + img(300, 150) + "<br/>" + L("Between", 25) + "<br/>" + img(300, 150) + "<br/>" + L("After", 10), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_34_InlineImageInLine_LineMovesWhole", intro(30) + table([row(L("Line", 22) + f'<br/>Before <img src="{IMG}" style="height: 60pt; width: 60pt;"/> after<br/>' + L("Next", 40), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_35_ImageCellBesideTextCell", intro(30) + table([row(img(500), L("Text", 90), "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_36_CellBackgroundImage_EachPiece", intro(30) + table([row(L("Bg", 90), "b", "c", attrs=f'style="background-image: url(\'{IMG}\'); background-repeat: repeat;"'), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_37_ImageWithCaptionBlock", intro(10) + table([row(L("Text", 30) + f'<div class="avoid">{img(300)}<div>Caption under the image</div></div>' + L("More", 5), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_38_DataUrlImagesInRows", intro(5) + table(["{{#each model.rows}}" + row("{{this.name}}", f'<img src="{IMG}" style="height: {{{{this.h}}}}pt; width: 100pt;"/>', "{{this.note}}") + "{{/each}}"], HEAD3) + AFTER,
    why="Bound rows: Chrome gets the expanded rows (print_chrome.sh expands the model)")
add(G, "TableSplit_39_ChartSvgInTallRow", intro(20) + table([row(f'<img src="{SVGIMG}" style="width: 160pt;"/>', L("Text", 90), "c"), AFTER3], HEAD3) + AFTER)

# ---------------------------------------------------------------- E. big fonts
add(G, "TableSplit_40_LargeFont36pt_BreaksBetweenLines", intro(20) + table([row(L("Big", 30), "b", "c", attrs='style="font-size: 36pt; line-height: 42pt;"'), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_41_LineTallerThanSpaceLeft_GoesToNextPiece", intro(52) + table([row('<span style="font-size: 72pt; line-height: 80pt;">Huge</span><br/>' + L("Small", 60), L("Mid", 90), "c", attrs='class="auto"')], HEAD3) + AFTER)
add(G, "TableSplit_42_MixedFontSizesInOneCell", intro(20) + table([row("".join(f'<div style="font-size: {s}pt; line-height: {s + 4}pt;">Size {s} line {i}</div>' for i, s in enumerate([10, 24, 12, 36, 14, 18] * 12)), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_43_LargeLineHeight", intro(20) + table([row(L("Tall line", 40), "b", "c", attrs='style="line-height: 36pt;"'), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_44_HeadingInCell_WithMargins", intro(20) + table([row(L("Text", 50) + '<h1 style="font-size: 24pt; line-height: 28pt; margin: 0; padding: 6pt 0;">Heading in the cell</h1>' + L("After heading", 30), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_45_LargeFontInOneCellSmallInOthers", intro(20) + table([row(L("Big", 30), L("Small", 100), L("Right", 5)), AFTER3], HEAD3, attrs='') .replace("<td>Big 1", '<td style="font-size: 30pt; line-height: 34pt;">Big 1') + AFTER)
add(G, "TableSplit_46_LineTallerThanAWholePage", table([row('<span style="font-size: 900pt; line-height: 950pt;">W</span>', "b", "c"), AFTER3]) + AFTER,
    chrome=False, why="A single line taller than a page: Scryber clips it with a warning (rule N); Chrome overflows the page")
add(G, "TableSplit_47_LargeFontHeaderRows", intro(10) + table(three(5, 130, 8), row("Header 1", "Header 2", "Header 3", attrs='style="font-size: 36pt; line-height: 42pt;"')) + AFTER)
add(G, "TableSplit_48_CustomFontInSplitCell", intro(20) + table([row(L("Open Sans", 90), "b", "c"), AFTER3], HEAD3) + AFTER,
    css="@font-face { font-family: 'TestSans'; src: url('../../../../../Scryber.UnitTest/Resources/OpenSans-Light.ttf'); } td { font-family: 'TestSans'; }")
add(G, "TableSplit_49_LetterSpacingAndWordSpacing", intro(20) + table([row(" ".join(f"word{i}" for i in range(1, 400)), "b", "c", attrs='style="letter-spacing: 1pt; word-spacing: 4pt;"'), AFTER3], HEAD3) + AFTER)

# ---------------------------------------------------------------- F. blocks inside cells
blk = lambda p, n, extra="": f'<div class="box"{extra}>{L(p, n)}</div>'
add(G, "TableSplit_50_DivsWithMarginsPaddingBorders", intro(20) + table([row("".join(blk(f"Block {b}", 8) for b in range(1, 12)), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_51_BlockSplitsInsideItsText", intro(40) + table([row(blk("Inner", 60), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_52_AvoidBlockInCell_MovesToNextPiece", intro(20) + table([row(L("Text", 60) + blk("Keep", 10, ' style="break-inside: avoid;"') + L("More", 5), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_53_AvoidBlockInCell_TallerThanPage", intro(20) + table([row(L("Text", 10) + blk("Keep", 80, ' style="break-inside: avoid;"') + L("More", 5), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_54_OrderedListInCell_NumbersContinue", intro(20) + table([row("<ol>" + "".join(f"<li>Item {i}</li>" for i in range(1, 91)) + "</ol>", "b", "c"), AFTER3], HEAD3) + AFTER,
    css="ol { margin: 0; padding-left: 30pt; }")
add(G, "TableSplit_55_FlexContainerInCell", intro(20) + table([row(L("Text", 35) + '<div style="display: flex;">' + "".join(f'<div class="box" style="flex: 1;">{L("Flex " + str(i), 8)}</div>' for i in range(1, 4)) + "</div>" + L("More", 30), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_56_RelativeBlockInCell", intro(20) + table([row(L("Text", 30) + blk("Moved", 40, ' style="position: relative; left: 20pt;"'), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_57_PageBreakBeforeInsideCell", intro(10) + table([row(L("Text", 10) + '<div style="page-break-before: always;">' + L("After break", 10) + "</div>", "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_58_CellPadding_TopFirstBottomLast", intro(30) + table([row(f'<td style="padding: 20pt;">{L("Padded", 90)}</td>', "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_59_CellBackgroundColour_EachPiece", intro(30) + table([row(f'<td style="background-color: #fde;">{L("Pink", 90)}</td>', '<td style="background-color: #def;">b</td>', "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_60_VerticalAlignMiddle_SplitCell", intro(30) + table([row(f'<td style="vertical-align: middle;">Middle</td>', L("Tall", 90), '<td style="vertical-align: bottom;">Bottom</td>'), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_61_PageNumberInSplitCell", intro(30) + table([row(L("Text", 40) + '<div>Page <page-number /></div>' + L("More", 20) + '<div>Page <page-number /></div>', L("Mid", 5) + '<div>Mid page <page-number /></div>', "c"), AFTER3], HEAD3) + AFTER,
    chrome=False, why="<page-number> is a Scryber element; the expected page is asserted directly")
add(G, "TableSplit_62_CounterInSplitCell", intro(30) + table([row("".join(f'<div class="ctr">Counted line</div>' for _ in range(90)), "b", "c"), AFTER3], HEAD3) + AFTER,
    css="tbody { counter-reset: n; } .ctr { counter-increment: n; } .ctr::before { content: counter(n) '. '; }")
add(G, "TableSplit_63_LinkInSplitCell", intro(30) + table([row(L("Text", 40) + '<br/><a href="https://example.com/one">Link on page two</a><br/>' + L("More", 10), L("Mid", 3) + '<br/><a href="https://example.com/two">Link in the second cell</a>', "c"), AFTER3], HEAD3) + AFTER,
    why="Chrome gives the text position; the link annotation's page is asserted directly")
add(G, "TableSplit_64_FloatInCell", intro(30) + table([row(L("Text", 24) + '<div style="float: right; width: 100pt;" class="box">' + L("Float", 6) + "</div>" + L("Beside", 40), "b", "c"), AFTER3], HEAD3) + AFTER)

# ---------------------------------------------------------------- G. nested tables
inner = lambda n, attrs="", head=True: table([row(f"In {i}", "x") for i in range(1, n + 1)], row("Inner H1", "Inner H2") if head else None, attrs=attrs)
add(G, "TableSplit_70_NestedTableFitsPiece", intro(10) + table([row(inner(10), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_71_NestedTableAcrossPieces", intro(30) + table([row(inner(80), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_72_NestedTallRowInsideTallRow", intro(30) + table([row(table([row(L("Inner tall", 90), "x")]), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_73_NestedRowsAvoid_MoveWithinPieces", intro(30) + table([row(table([row(L(f"Inner {i}", 6), "x") for i in range(1, 15)]), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_74_NestedTableBesideTextCell", intro(30) + table([row(inner(60), L("Text", 90), "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_75_NestedTableWithBorderCollapse", intro(30) + table([row(inner(60, 'style="border-collapse: separate; border-spacing: 2pt;"'), inner(60), "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_76_ThreeLevelsDeep", intro(30) + table([row(table([row(table([row(L("Deep", 90), "z")]), "y")]), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_77_NestedTableWithImages", intro(30) + table([row(table([row(img(250, 120), "x") for _ in range(5)]), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_78_NestedAutoRowInsideAvoidRow", intro(30) + table([row(table([row(L("Inner auto", 90), "x", attrs='class="auto"')]), "b", "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_79_NestedTableInRowspanCell", intro(20) + table([row(f'<td rowspan="2">{inner(70)}</td>', "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)

# ---------------------------------------------------------------- H. table structure
add(G, "TableSplit_80_ColspanTallRow", intro(30) + table([ABOVE3, row(f'<td colspan="2">{L("Spanning", 90)}</td>', "c"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_83_BorderSeparateWithSpacing_Sliced", intro(30) + table(three(5, 90, 8), HEAD3, attrs='style="border-collapse: separate; border-spacing: 4pt;"') + AFTER)
add(G, "TableSplit_84_ExplicitRowHeightTallerThanPage", table([row('<td style="height: 1000pt;">Fixed</td>', "b", "c"), AFTER3]) + AFTER,
    chrome=False, why="An explicit row height: Scryber clips with a warning (rule N); in Chrome a row height is a minimum")
add(G, "TableSplit_85_CellOverflowHidden", intro(30) + table([row(f'<td style="overflow: hidden; height: 200pt;">{L("Hidden", 40)}</td>', "b", "c"), AFTER3], HEAD3) + AFTER,
    chrome=False, why="Overflow hidden on a cell: Scryber clips with a warning (rule N)")
add(G, "TableSplit_86_EmptyAndHiddenCells", intro(30) + table([row("", L("Mid", 90), '<td style="display: none;">hidden</td>'), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_87_EachBoundRows_OneTall", intro(5) + table(["{{#each model.rows}}" + row("{{this.name}}", "{{this.text}}", "c") + "{{/each}}"], HEAD3) + AFTER,
    why="Bound rows: Chrome gets the expanded rows (print_chrome.sh expands the model)")
add(G, "TableSplit_88_ColumnWidthsSameOnEveryPiece", intro(20) + table([row('<td style="width: 20%;">' + L("Narrow", 90) + "</td>", '<td style="width: 50%;">wide</td>', "rest"), AFTER3], HEAD3) + AFTER)
add(G, "TableSplit_89_CaptionOnSplitTable", intro(20) + table(three(5, 90, 8), HEAD3).replace("<table>", "<table><caption>The caption</caption>", 1) + AFTER)

# ---------------------------------------------------------------- I. other contexts
add(G, "TableSplit_92_TableInMultiColumn", '<div style="column-count: 2; column-gap: 20pt;">' + intro(20) + table([row(L("Col", 90), "b")]) + "</div>" + AFTER)
add(G, "TableSplit_93_TableInFixedHeightContainer", '<div style="height: 300pt; overflow: hidden;">' + table([row(L("Fixed", 90), "b", "c")]) + "</div>" + AFTER,
    chrome=False, why="A fixed-height container: Scryber doesn't split and clips with a warning (rule N)")
add(G, "TableSplit_94_TableInAbsoluteBlock", '<div style="position: absolute; top: 400pt; left: 0; width: 400pt;">' + table([row(L("Abs", 90), "b")]) + "</div>" + intro(5),
    why="Chrome splits absolute content across pages; Scryber keeps it on its page")
add(G, "TableSplit_95_InlineBlockTable_MeasuringNeverSplits", intro(30) + '<div style="display: inline-block;">' + table([row(L("Inline", 90), "b")], attrs='style="width: auto;"') + "</div>" + AFTER)
add(G, "TableSplit_96_TableInHeaderOrFooter", '<header>' + table([row("Header cell", "b")]) + "</header>" + intro(10) + table(three(5, 90, 8), HEAD3) + AFTER,
    chrome=False, why="Scryber page headers repeat on every page; Chrome has no equivalent")
add(G, "TableSplit_97_ContinuationHeaderWithSplitRow", intro(10) + table(three(5, 150, 8), HEAD3) + AFTER + '<continuation-header><div>Continued</div></continuation-header>',
    chrome=False, why="<continuation-header> is a Scryber element")
add(G, "TableSplit_98_NamedPageChangeMidRow", intro(10) + '<div style="page: wide;">' + table(three(5, 150, 8), HEAD3) + "</div>" + AFTER,
    css="@page wide { size: A4 landscape; }")
add(G, "TableSplit_99_LandscapePageSplit", intro(10) + table(three(5, 90, 8), HEAD3) + AFTER, css="@page { size: A4 landscape; }")

# ---------------------------------------------------------------- K. never silent
add(G, "TableSplit_100_SplitRowInsideDiv", intro(20) + '<div class="box">' + table(three(5, 90, 8), HEAD3) + "</div>" + AFTER, why="Re-entering a page must not shrink the table piece (or the div around it) to nothing")
add(G, "TableSplit_101_SplitRowInsideTwoDivs", intro(20) + '<div style="padding: 6pt;"><div class="box">' + table(three(70, 120, 8), HEAD3) + "</div></div>" + AFTER, why="Every block on the path is re-entered and closed again")
add(G, "TableSplit_N1_ClippedRow_WarnsInTraceLog", table([row('<td style="height: 1000pt;">Fixed</td>', "b", "c"), AFTER3]), chrome=False, why="Trace log only. The height is on the cell: Scryber ignores height on a <tr>")
add(G, "TableSplit_N2_ClippedCell_Warns", table([row(f'<td style="overflow: hidden; height: 100pt;">{L("Hidden", 40)}</td>', "b", "c")]), chrome=False, why="Trace log only")
add(G, "TableSplit_N3_TruncatedBlock_Warns", '<div style="height: 200pt; overflow: hidden;">' + L("Cut", 40) + "</div>", chrome=False, why="Trace log only")
add(G, "TableSplit_N4_NoWarningWhenNothingClipped", intro(10) + table(three(5, 20, 8), HEAD3) + blk("Fits", 5, ' style="break-inside: avoid;"'), chrome=False, why="Trace log only")

# ---------------------------------------------------------------- J. avoid blocks
G = "Avoid"
add(G, "Avoid_01_AvoidBlockFits_MovesWhole", intro(40) + blk("Keep", 30, ' style="break-inside: avoid;"') + AFTER)
add(G, "Avoid_02_AvoidBlockTallerThanPage_MovesOnceThenSplits", intro(40) + blk("Keep", 90, ' style="break-inside: avoid;"') + AFTER)
add(G, "Avoid_03_AvoidBlockAtTopOfPage_SplitsInPlace", blk("Keep", 90, ' style="break-inside: avoid;"') + AFTER)
add(G, "Avoid_04_NestedAvoidBlocks", intro(30) + '<div class="box avoid">' + L("Outer", 10) + blk("Inner", 20, ' style="break-inside: avoid;"') + L("Outer after", 50) + "</div>" + AFTER)
add(G, "Avoid_05_AvoidTableTallerThanPage", intro(40) + table([row(f"Row {i}", "b", "c") for i in range(1, 80)], HEAD3, attrs='class="avoid"') + AFTER)
add(G, "Avoid_06_AvoidInMultiColumn", '<div style="column-count: 2; column-gap: 20pt;">' + intro(30) + blk("Keep", 40, ' style="break-inside: avoid;"') + "</div>" + AFTER)
add(G, "Avoid_07_AvoidAfterPageBreakBefore", intro(10) + '<div style="page-break-before: always;">' + blk("Keep", 90, ' style="break-inside: avoid;"') + "</div>" + AFTER)
add(G, "Avoid_09_TableInAvoidBlockTallerThanPage", intro(20) + '<div class="box avoid"><div>Heading</div>' + table([row(f"Row {i}", "b", "c") for i in range(1, 80)], HEAD3) + "</div>" + AFTER)
add(G, "Avoid_10_TableInAvoidBlockFits_MovesWhole", intro(40) + '<div class="box avoid"><div>Heading</div>' + table([row(f"Row {i}", "b", "c") for i in range(1, 21)], HEAD3) + "</div>" + AFTER)
add(G, "Avoid_08_AvoidBoundRepeat_NoRunaway", intro(10) + "{{#each model.blocks}}" + '<div class="box avoid">{{this.text}}</div>' + "{{/each}}" + AFTER,
    why="Bound blocks: Chrome gets the expanded blocks (print_chrome.sh expands the model)")

# ---------------------------------------------------------------- L. CSS tables
G = "CSSTableSplit"
cr = lambda *cells, cls="r": f'<div class="{cls}">' + "".join(f'<div class="c">{c}</div>' for c in cells) + "</div>"
ct = lambda rows, head=None, foot=None, attrs="": f'<div class="t"{(" " + attrs) if attrs else ""}>' + (f'<div class="hg">{head}</div>' if head else "") + "".join(rows) + (f'<div class="fg">{foot}</div>' if foot else "") + "</div>"
CHEAD = cr("H1", "H2", "H3")
CABOVE = cr("Above a", "b", "c")
CAFTER = cr("Row after", "x", "y")
cthree = lambda l, m, r, cls="r": [CABOVE, cr(L("Left", l), L("Mid", m), L("Right", r), cls=cls), CAFTER]
add(G, "CSSTableSplit_01_RowFitsSpaceLeft", intro(10) + ct(cthree(3, 10, 4)) + AFTER)
add(G, "CSSTableSplit_02_RowFitsFreshPage_MovesWhole", intro(40) + ct(cthree(5, 40, 8)) + AFTER)
add(G, "CSSTableSplit_03_TallCell_MovesOnceThenSplits", intro(40) + ct([CABOVE, cr(L("Tall", 90), "b", "c"), CAFTER]) + AFTER)
add(G, "CSSTableSplit_04_ThreeCellsMiddleTall", intro(40) + ct(cthree(5, 90, 8)) + AFTER)
add(G, "CSSTableSplit_05_RightCellRunsLongest", intro(40) + ct(cthree(5, 90, 130)) + AFTER)
add(G, "CSSTableSplit_06_AutoRow_SplitsInPlace", intro(40) + ct(cthree(5, 40, 8, cls="r auto")) + AFTER)
add(G, "CSSTableSplit_07_AvoidOnTableDiv", intro(40) + ct([cr(f"Row {i}", "b", "c") for i in range(1, 31)], attrs='style="break-inside: avoid;"') + AFTER)
add(G, "CSSTableSplit_08_LoneCellDivs_NoTableAround_StillStack", intro(40) + f'<div class="c">{L("Lone", 90)}</div><div class="c">{L("Next", 5)}</div>' + AFTER,
    chrome=False, why="Decided 26 Nov: Scryber keeps stacking these; Chrome puts them in an anonymous table")
add(G, "CSSTableSplit_09_CellDivsWithoutRowDiv", intro(40) + '<div class="t">' + f'<div class="c">{L("Left", 5)}</div><div class="c">{L("Mid", 90)}</div><div class="c">{L("Right", 8)}</div>' + "</div>" + AFTER)
add(G, "CSSTableSplit_10_HeaderGroupDivRepeats", intro(10) + ct(cthree(5, 150, 8), CHEAD) + AFTER)
add(G, "CSSTableSplit_11_FooterGroupDivAtEnd", intro(10) + ct(cthree(5, 90, 8), CHEAD, cr("F1", "F2", "F3")) + AFTER)
add(G, "CSSTableSplit_12_CellDivWithImage", intro(40) + ct([cr("Left", img(1100), "Right"), CAFTER]) + AFTER)
add(G, "CSSTableSplit_13_CellDivWithInnerBlocks", intro(20) + ct([cr(L("Text", 60) + blk("Keep", 10, ' style="break-inside: avoid;"') + "".join(blk(f"Block {b}", 8) for b in range(1, 6)), "b", "c"), CAFTER]) + AFTER)
add(G, "CSSTableSplit_14_CellDivWithNestedTable", intro(30) + ct([cr(inner(80), "b", "c"), CAFTER]) + AFTER)
add(G, "CSSTableSplit_15_CellDivLargeFont", intro(20) + ct([cr(L("Big", 30), "b", "c"), CAFTER]).replace('<div class="c">Big 1', '<div class="c" style="font-size: 36pt; line-height: 42pt;">Big 1') + AFTER)
add(G, "CSSTableSplit_16_CellDivBordersAndBackground", intro(30) + ct([cr(L("Pink", 90), "b", "c"), CAFTER]).replace('<div class="c">Pink 1', '<div class="c" style="background-color: #fde; border: 3pt solid #c36;">Pink 1') + AFTER)
add(G, "CSSTableSplit_17_BorderCollapseOnTableDiv", intro(30) + ct(cthree(5, 90, 8), attrs='style="border-collapse: separate; border-spacing: 4pt;"') + AFTER)
add(G, "CSSTableSplit_18_PageNumberInCellDiv", intro(30) + ct([cr(L("Text", 40) + "<div>Page <page-number /></div>", L("Mid", 5) + "<div>Mid page <page-number /></div>", "c"), CAFTER]) + AFTER,
    chrome=False, why="<page-number> is a Scryber element; the expected page is asserted directly")
add(G, "CSSTableSplit_19_CellDivInsideFlex", intro(30) + '<div style="display: flex;"><div style="flex: 1;">' + ct(cthree(5, 90, 8)) + "</div></div>" + AFTER)
add(G, "CSSTableSplit_20_MixedTableAndCellDivs", intro(30) + ct([cr(table([row(L("Inner", 70), "x")]), "b", "c"), CAFTER]) + AFTER)

# ---------------------------------------------------------------- M. CSS grid
G = "GridSplit"
gi = lambda *items: "".join(i if i.startswith("<div") else f"<div>{i}</div>" for i in items)
grid = lambda items, attrs="": f'<div class="g"{(" " + attrs) if attrs else ""}>{items}</div>'
GAFTER = gi("Row after", "x", "y")
add(G, "GridSplit_01_GridRowFitsSpaceLeft", intro(10) + grid(gi(L("Left", 3), L("Mid", 10), L("Right", 4)) + GAFTER) + AFTER)
add(G, "GridSplit_02_GridRowFitsFreshPage_MovesWhole", intro(40) + grid(gi(L("Left", 5), L("Mid", 40), L("Right", 8)) + GAFTER) + AFTER)
add(G, "GridSplit_03_GridItemTallerThanPage_MovesOnceThenSplits", intro(40) + grid(gi(L("Tall", 90), "b", "c") + GAFTER) + AFTER)
add(G, "GridSplit_04_ThreeColumnsMiddleTall", intro(40) + grid(gi(L("Left", 5), L("Mid", 90), L("Right", 8)) + GAFTER) + AFTER)
add(G, "GridSplit_05_RightItemRunsLongest", intro(40) + grid(gi(L("Left", 5), L("Mid", 90), L("Right", 130)) + GAFTER) + AFTER)
add(G, "GridSplit_06_GridItemsAuto_SplitInPlace", intro(40) + grid(gi(*(f'<div class="auto">{x}</div>' for x in (L("Left", 5), L("Mid", 40), L("Right", 8)))) + GAFTER) + AFTER)
add(G, "GridSplit_07_OneItemAvoid_RowKeptTogether", intro(40) + grid(gi(f'<div class="auto">{L("Left", 5)}</div>', f'<div class="auto">{L("Mid", 40)}</div>', f'<div class="avoid">{L("Right", 8)}</div>') + GAFTER) + AFTER)
add(G, "GridSplit_08_ItemSpanningTwoRows_Tall", intro(30) + grid(gi(f'<div style="grid-row: span 2;">{L("Span", 90)}</div>', "A1", "A2", "B1", "B2") + GAFTER) + AFTER)
add(G, "GridSplit_09_ItemSpanningColumns_Tall", intro(30) + grid(gi(f'<div style="grid-column: span 2;">{L("Wide", 90)}</div>', "c") + GAFTER) + AFTER)
add(G, "GridSplit_10_ExplicitRowTracks", intro(30) + grid(gi(L("Fixed", 40), "b", "c") + GAFTER, 'style="grid-template-rows: 200pt 40pt;"') + AFTER,
    chrome=False, why="Fixed row tracks: Scryber clips with a warning (rule N); Chrome overflows the track")
add(G, "GridSplit_11_RowGapKeptAcrossPieces", intro(30) + grid(gi(L("Left", 5), L("Mid", 90), L("Right", 8)) + GAFTER, 'style="row-gap: 12pt; column-gap: 6pt;"') + AFTER)
add(G, "GridSplit_12_AutoFillColumnsSameOnEveryPiece", intro(30) + grid(gi(L("Tall", 90), "b", "c", "d") + GAFTER, 'style="grid-template-columns: repeat(auto-fill, 120pt);"') + AFTER)
add(G, "GridSplit_13_GridItemWithImage", intro(40) + grid(gi("Left", img(1100), "Right") + GAFTER) + AFTER)
add(G, "GridSplit_14_GridItemWithNestedTable", intro(30) + grid(gi(inner(80), "b", "c") + GAFTER) + AFTER)
add(G, "GridSplit_15_GridItemWithInnerBlocksAvoid", intro(20) + grid(gi(L("Text", 60) + blk("Keep", 10, ' style="break-inside: avoid;"') + "".join(blk(f"Block {b}", 8) for b in range(1, 6)), "b", "c") + GAFTER) + AFTER)
add(G, "GridSplit_16_GridItemLargeFont", intro(20) + grid(gi(f'<div style="font-size: 36pt; line-height: 42pt;">{L("Big", 30)}</div>', "b", "c") + GAFTER) + AFTER)
add(G, "GridSplit_17_AlignItemsInSplitRow", intro(30) + grid(gi(L("Left", 5), L("Mid", 90), L("Right", 8)) + GAFTER, 'style="align-items: center;"') + AFTER)
add(G, "GridSplit_18_GridInsideTableCell_Tall", intro(30) + table([row(grid(gi(L("Left", 5), L("Mid", 90), L("Right", 8))), "b"), AFTER3]) + AFTER)
add(G, "GridSplit_19_NamedAreasTallArea", intro(30) + grid(gi(f'<div style="grid-area: side;">{L("Side", 90)}</div>', '<div style="grid-area: main;">Main</div>', '<div style="grid-area: foot;">Foot</div>'),
    'style="grid-template-columns: 1fr 2fr; grid-template-areas: \'side main\' \'side foot\';"') + AFTER)
add(G, "GridSplit_20_GridItemsFromEach", intro(10) + grid("{{#each model.items}}<div>{{this.text}}</div>{{/each}}") + AFTER,
    why="Bound items: Chrome gets the expanded items (print_chrome.sh expands the model)")

# ---------------------------------------------------------------- O. rowspans
G = "ImageFit"
TALL = "../../../Images/tall-strip.jpg"   # 300 x 3000 px, taller than a page at any width it is given here
WHY_FIT = "Rule I, decided 26 Nov: Scryber never slices an image as Chrome does - it shrinks one with no set height to fit the page, and clips (and reports) one whose height is set"
add(G, "ImageFit_01_InCell_NoHeight_Shrinks", intro(10) + table([row("Left", f'<img src="{TALL}"/>', "Right"), AFTER3]) + AFTER, chrome=False, why=WHY_FIT)
add(G, "ImageFit_02_InBlock_NoHeight_Shrinks", intro(10) + f'<div><img src="{TALL}"/></div>' + AFTER, chrome=False, why=WHY_FIT)
add(G, "ImageFit_03_AtTopOfPage_NoHeight_ShrinksInPlace", f'<div><img src="{TALL}"/></div>' + AFTER, chrome=False, why=WHY_FIT)
add(G, "ImageFit_04_InSplitCellAfterText_Shrinks", intro(10) + table([row(L("Text", 30) + f'<br/><img src="{TALL}"/><br/>' + L("More", 5), "b", "c"), AFTER3], HEAD3) + AFTER, chrome=False, why=WHY_FIT)
add(G, "ImageFit_05_InBlock_ExplicitHeight_Clipped", intro(10) + f'<div><img src="{IMG}" style="height: 1100pt; width: 200pt;"/></div>' + AFTER, chrome=False, why=WHY_FIT)
add(G, "ImageFit_06_InCell_ExplicitHeight_Clipped", intro(10) + table([row("Left", f'<img src="{IMG}" style="height: 1100pt; width: 200pt;"/>', "Right"), AFTER3]) + AFTER, chrome=False, why=WHY_FIT)
add(G, "ImageFit_08_BeyondMinimumScale_Clipped", intro(10) + '<div><img src="../../../Images/tall-strip-4000.jpg"/></div>' + AFTER, chrome=False, why="Fitting a 4000pt image to an 802pt page would scale it to 0.2, below the default minimum scale reduction (0.249): it keeps its size, is clipped, and is reported")
add(G, "ImageFit_07_FitsFreshPage_MovesNotShrunk", intro(40) + f'<div><img src="{IMG}" style="width: 400pt;"/></div>' + AFTER, chrome=False, why="An image that fits a fresh page moves there at its own size")

G = "RowspanSplit"
span = lambda n, text: f'<td rowspan="{n}">{text}</td>'
add(G, "RowspanSplit_01_GroupFitsSpaceLeft", intro(10) + table([row(span(2, L("Span", 10)), "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_02_GroupFitsFreshPage_MovesWhole", intro(40) + table([row(span(3, L("Span", 40)), "A1", "A2"), row("B1", "B2"), row("C1", "C2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_03_SpanCellTallerThanPage_NoRowLost", intro(40) + table([row(span(2, L("Span", 90)), "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_04_SpannedRowsShareTheExtraHeight", intro(10) + table([row(span(3, L("Span", 120)), "A1", "A2"), row("B1", "B2"), row("C1", "C2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_05_TallCellInSecondRowOfGroup", intro(40) + table([row(span(2, "Span 1<br/>Span 2"), "A1", "A2"), row(L("B1", 90), "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_06_Rowspan3_MiddleRowTall", intro(20) + table([row(span(3, L("Span", 5)), "A1", "A2"), row(L("B1", 90), "B2"), row("C1", "C2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_07_GroupSpansThreePages", intro(20) + table([row(span(2, L("Span", 160)), "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_08_ChainedRowspans", intro(20) + table([row(span(2, L("First span", 30)), "A1", "A2"), row(span(2, L("Second span", 80)), "B2"), row("C1", "C2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_09_GroupStartsNearPageBottom", intro(53) + table([row(span(2, L("Span", 40)), "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_10_RowspanWithColspan", intro(30) + table([row(f'<td rowspan="2" colspan="2">{L("Block span", 90)}</td>', "A3"), row("B3"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_11_GroupFirstInTable_HeaderRepeats", intro(30) + table([row(span(2, L("Span", 90)), "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_12_GroupLastInTable_FooterAfter", intro(30) + table([ABOVE3, row(span(2, L("Span", 90)), "A1", "A2"), row("B1", "B2")], HEAD3, row("F1", "F2", "F3")) + AFTER)
add(G, "RowspanSplit_13_GroupRowsAuto", intro(40) + table([row(span(2, L("Span", 40)), "A1", "A2", attrs='class="auto"'), row("B1", "B2", attrs='class="auto"'), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_14_GroupRowsAvoid_MovesWhole", intro(40) + table([row(span(2, L("Span", 40)), "A1", "A2", attrs='class="avoid"'), row("B1", "B2", attrs='class="avoid"'), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_15_SpanCellWithImage", intro(30) + table([row(span(2, L("Text", 10) + "<br/>" + img(600)), "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_16_SpanCellWithNestedTable", intro(30) + table([row(span(2, inner(80)), "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_17_SpanCellVerticalAlignMiddle", intro(30) + table([row(f'<td rowspan="2" style="vertical-align: middle;">Middle</td>', L("A1", 90), "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_18_GroupAfterSplitRow", intro(10) + table([row(L("Tall", 90), "b", "c"), row(span(2, L("Span", 20)), "A1", "A2"), row("B1", "B2"), AFTER3], HEAD3) + AFTER)
add(G, "RowspanSplit_19_GroupFromEach", intro(10) + table(["{{#each model.groups}}" + row(span(2, "{{this.span}}"), "{{this.a}}", "a") + row("{{this.b}}", "b") + "{{/each}}"], HEAD3) + AFTER,
    why="Bound groups: Chrome gets the expanded rows (print_chrome.sh expands the model)")
add(G, "RowspanSplit_20_RowAboveGroupStays", intro(30) + table([row("Row X", "x", "x"), row("Row A", "a", "a"), row(span(2, L("Span", 40)), "A1", "A2"), row("B1", "B2"), AFTER3]) + AFTER)


# ---------------------------------------------------------------- models for the bound cases
def words(prefix, n):
    """Plain text that wraps to many lines: bound values are text, so they can't carry <br/>."""
    return " ".join(f"{prefix} {i}" for i in range(1, n + 1))


MODELS = {
    "TableSplit_25_AutoRow_BoundExpression": {"split": "auto"},
    "TableSplit_38_DataUrlImagesInRows": {"rows": [{"name": f"Row {i}", "h": 60 if i != 4 else 700, "note": f"Note {i}"} for i in range(1, 9)]},
    "TableSplit_87_EachBoundRows_OneTall": {"rows": [{"name": f"Row {i}", "text": (words("Bound", 600) if i == 5 else f"Text {i}")} for i in range(1, 12)]},
    "Avoid_08_AvoidBoundRepeat_NoRunaway": {"blocks": [{"text": words(f"B{i}", 900 if i == 2 else 60)} for i in range(1, 5)]},
    "GridSplit_20_GridItemsFromEach": {"items": [{"text": (words("Bound", 600) if i == 4 else f"Item {i}")} for i in range(1, 10)]},
    "RowspanSplit_19_GroupFromEach": {"groups": [{"span": words(f"S{i}", 600 if i == 2 else 10), "a": f"A{i}", "b": f"B{i}"} for i in range(1, 4)]},
}


def write():
    manifest = []
    for c in cases:
        folder = os.path.join(ROOT, c["group"])
        os.makedirs(folder, exist_ok=True)
        css = BASE_CSS + (c["css"] + "\n" if c["css"] else "")
        doc = ('<!DOCTYPE html>\n<html xmlns="http://www.w3.org/1999/xhtml">\n<head>\n'
               f'<title>{c["name"]}</title>\n<style>\n{css}</style>\n</head>\n<body>\n{c["body"]}\n</body>\n</html>\n')
        path = os.path.join(folder, c["name"] + ".html")
        with open(path, "w") as f:
            f.write(doc)
        model = MODELS.get(c["name"])
        if model is not None:
            with open(os.path.join(folder, c["name"] + ".json"), "w") as f:
                json.dump(model, f, indent=1)
        manifest.append({"name": c["name"], "group": c["group"], "chrome": c["chrome"], "why": c["why"], "bound": model is not None})
    with open(os.path.join(ROOT, "manifest.json"), "w") as f:
        json.dump(manifest, f, indent=1)
    print(f"{len(cases)} cases, {sum(1 for c in cases if c['chrome'])} with a Chrome reference, written to {ROOT}")


if __name__ == "__main__":
    write()
