"""How the console is laid out. In the program itself, so that a packed one needs no file beside it.

Filled surfaces instead of lines: the page is the darkest, a card lies on it, the strip on top of a card is lighter.
"""

#: Both the console and the start menu.
SHARED = """
Screen { layout: vertical; background: $background; }
Footer { background: $panel; }
FooterKey .footer-key--key { text-style: bold; padding: 0 0 0 1; background: $panel; }
FooterKey .footer-key--description { padding: 0 1 0 1; background: $panel; }
FooterKey:hover, FooterKey:hover .footer-key--key, FooterKey:hover .footer-key--description { background: $track; }

/* Textual lightens what has the focus. Here the cursor in it says enough. */
OptionList, OptionList:focus, DataTable, DataTable:focus, Tree, Tree:focus, RichLog, RichLog:focus,
Input, Input:focus { background-tint: $foreground 0%; }

ToastRack { align: right bottom; margin-bottom: 1; }
Toast { width: 40; max-width: 80%; padding: 0 1; margin-top: 1; background: $track; }
Toast.-information { border-left: outer $primary; }
Toast.-information .toast--title { color: $primary; }
Toast.-warning .toast--title { color: $warning; }
Toast.-error .toast--title { color: $error; }

CommandPalette { background: $background 70%; }
CommandPalette > Vertical { width: 80%; max-width: 76; background: $surface; }
CommandPalette SearchIcon { display: none; }
CommandPalette #--input { border: none; background: $panel; padding: 0 1; }
CommandPalette CommandList { border: none; background: $surface; scrollbar-size-vertical: 1; }
CommandPalette LoadingIndicator { display: none; }
"""

STYLE = (
    SHARED
    + """
#header { height: auto; padding: 0 1; background: $panel; }
#status { height: auto; max-height: 6; padding: 0 1; background: $hero; }
#status.-alert { background: $warning 18%; }
#bar { height: 1; background: $panel; }
#heading { width: 1fr; padding: 0 1; text-style: bold; color: $primary; }
#buttons { width: auto; height: 1; padding: 0 1; }
.do { width: auto; min-width: 6; margin-left: 1; background: $track; color: $foreground; border: none; }
.do.-hot { background: $primary; color: $ink; text-style: bold; }
.do:hover, .do:focus { background: $primary 45%; color: $foreground; }
#do-stop { color: $error; }

Tabs { width: 1fr; height: 1; }
Tabs Underline { display: none; }
Tab { padding: 0 1; color: $foreground 62%; }
Tab.-active, Tabs:focus Tab.-active { background: $background; color: $primary; text-style: bold; }
Tabs:focus Tab.-active { text-style: bold underline; }
#pages { height: 1fr; }
.sheet { height: 1fr; }

#sheet { height: 1fr; scrollbar-size-vertical: 1; }
.card { height: auto; background: $surface; text-wrap: nowrap; text-overflow: ellipsis; }
#loop { height: 9; padding: 1 1 0 1; background: $hero; margin-bottom: 1; }
/* Two columns, or three. The rows are cut so that a card may begin where its neighbour has not ended:
   character 1, income 2, supplies 2, what comes last 1. */
#cards { layout: grid; height: 1fr; min-height: 21; grid-size: 2 4; grid-columns: 1fr 1fr; grid-gutter: 1 1;
    grid-rows: 6 2 1fr 6; }
#cards > .card { height: 100%; }
#income, #stocks, .-party #party { row-span: 2; }
#recent { column-span: 2; }
#party { display: none; }
.-party #party { display: block; }
.-party #stocks { row-span: 1; }
.-party #haul { display: none; }

.-wide #sheet { padding: 0 1; }
.-wide #cards { grid-size: 3 3; grid-columns: 1fr 1fr 1fr; grid-rows: 6 3 1fr; }
.-wide #haul { row-span: 2; }
.-wide .-party #cards { grid-size: 3 4; grid-rows: 6 2 1fr 6; }
.-wide .-party #recent { column-span: 3; }
.-wide .-party #haul { row-span: 1; }
.-wide .-party #party { row-span: 3; }
.-wide .-party #stocks { row-span: 2; }
.-wide .-party #haul { display: block; }

.-huge #cards { grid-rows: 6 9 1fr; }
.-huge .-party #cards { grid-rows: 6 9 1fr 11; }

.-mid #loop { height: 7; padding: 0 1; margin: 0; }
.-mid #cards, .-mid .-party #cards { grid-gutter: 0 1; grid-rows: 6 3 1fr 5; min-height: 19; }
.-short #loop { height: 4; padding: 0 1; margin: 0; }
.-short #cards { grid-gutter: 0 1; grid-rows: 6 1 1fr 4; min-height: 15; }
.-short .-party #cards { grid-gutter: 0 1; grid-rows: 6 1 1fr 3; min-height: 15; }
.-mid.-wide #cards, .-short.-wide #cards { grid-rows: 6 3 1fr; }
.-mid.-wide .-party #cards { grid-rows: 6 3 1fr 5; }
.-short.-wide .-party #cards { grid-rows: 6 1 1fr 4; }

.-narrow #bar, .-pair #bar, .-tiny #bar { height: 2; layout: vertical; }
.-narrow Tabs, .-pair Tabs, .-tiny Tabs { width: 100%; }
.-narrow #buttons, .-pair #buttons, .-tiny #buttons { width: 100%; background: $background; }
.-pair .do, .-narrow .do, .-tiny .do { margin: 0 1 0 0; }
.-tiny .do { margin: 0; }
.-tiny #income, .-tiny #haul { display: none; }
.-narrow #loop, .-tiny #loop { height: auto; padding: 0 1; margin: 0; }
.-narrow #cards, .-tiny #cards { layout: vertical; height: auto; min-height: 0; }
.-narrow #cards > .card, .-tiny #cards > .card { height: auto; }

#log-tools { height: 1; background: $surface; }
#log-filter, #goods-filter, #plan-filter { width: auto; height: 1; }
.chip { width: auto; min-width: 6; margin-right: 1; background: $track; color: $foreground 70%; border: none; }
.chip.-on { background: $primary; color: $ink; text-style: bold; }
.chip:hover, .chip:focus { background: $primary 45%; }
#log-search { width: 1fr; max-width: 40; background: $track; }
#journal { height: 1fr; padding: 0 1; background: $surface; scrollbar-size-vertical: 1; }
#log-foot { height: 1; padding: 0 1; background: $panel; }

#goods-head, #plan-head { height: 1; padding: 0 1; background: $surface; }
#goods-filter, #plan-filter { background: $surface; width: 100%; padding: 0 1; }
#log-tools { padding: 0 1; }
#goods-table { height: 1fr; background: $surface; scrollbar-size-vertical: 1; }
DataTable > .datatable--header { background: $panel; color: $primary; text-style: bold; }
DataTable > .datatable--odd-row { background: $surface; }
DataTable > .datatable--even-row { background: $hero; }
DataTable > .datatable--cursor { background: $primary 30%; color: $foreground; text-style: bold; }
#goods-moved, #goods-stocks { max-height: 8; text-wrap: wrap; }
.-tiny #goods-moved { max-height: 3; }

#plan-news { height: auto; max-height: 40%; border-left: thick $warning; padding: 0 1; background: $hero; }
#plan-result, #details-text { height: auto; }
#plan-tree { height: 1fr; padding: 0 1; background: $surface; scrollbar-size-vertical: 1; }
Tree > .tree--cursor, Tree:focus > .tree--cursor { background: $primary 30%; color: $foreground; text-style: bold; }
Tree > .tree--guides { color: $track-line; }
#plan-about { height: auto; max-height: 4; min-height: 1; padding: 0 1; background: $panel; color: $foreground 80%; }
#details-box { height: 1fr; padding: 0 1; background: $surface; scrollbar-size-vertical: 1; }

.box { height: auto; max-height: 1fr; margin: 1 2; padding: 1 1; border: none; background: $surface;
    scrollbar-size-vertical: 1; }
.box > .option-list--option { padding: 0 1; }
#pick-hint { height: 1; margin: 0 2; color: $foreground 62%; }
"""
)
