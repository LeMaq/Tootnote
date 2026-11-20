# Tonnetz — screen design: a fixed frame of widgets

The main screen is a **fixed frame**. It is exactly the size of the window (or phone screen) and never scrolls. It is
divided into **widgets** (Key, Progression, Shape, Keyboard, Fretboard, Theory). Each widget keeps a fixed place for a
given window size. If a widget has more content than it can show, it does one of two things, and never scrolls:

* **pages** it: a ‹ 1 / 3 › pager turns a whole page at a time; or
* keeps it **one tap away**: tabs, a navigation bar/rail, a "Why this key" pop-up, a "more" (⋯) menu.

The two dialogs (chord picker, identify) follow the same rules.

## Why: the research behind it

| Source | What it says | What we do with it |
|---|---|---|
| **Stephen Few**, *Dashboard Confusion* (2004) and *Information Dashboard Design* (2006) | A dashboard shows the most important information needed for a goal, fits on **a single screen**, and can be monitored **at a glance**. He lists "exceeding the boundaries of a single screen" as common mistake no. 1. | The workstation layout puts key, progression, shape, piano/score, fretboard and theory on one screen. Nothing is below a fold. |
| **Nielsen Norman Group**, *Scrolling and Attention* (eye tracking, 2018) | Users spent about **57 %** of their viewing time above the fold and **74 %** in the first two screenfuls. Attention drops sharply after the fold. | We don't put content below the fold, because content there gets far less attention. |
| **Nielsen Norman Group**, *Interaction cost* | Interaction cost is the total mental and physical effort needed to reach a goal: reading, **scrolling**, looking around for information, clicking, and memory load. | A scroll position is something the user has to search for and remember. A page or tab is a named, fixed location you reach in one tap. |
| **Scarr, Cockburn, Gutwin** — *Supporting and exploiting spatial memory in user interfaces* (2013); *Testing the robustness … of spatially consistent interfaces* (CHI 2013); Gutwin et al., GI 2020 | People learn **where** things are and find them again quickly, as long as items don't move. Interfaces that rearrange items break this. Spatially stable layouts made revisiting items faster. | Widgets don't move when their content changes. Lists page in place: an item stays at the same spot on the same page. Tabs and pagers keep fixed positions, and a pager row keeps its height whether it is shown or not. |
| **Shneiderman**, *The Eyes Have It* (1996) — "overview first, zoom and filter, then details on demand" | Start from an overview, then narrow down, then open details when asked for. | **Overview:** the progression strip and the key. **Zoom:** select a bar. **Details on demand:** shape, piano, fretboard, theory tabs, "Why this key". |
| **Cockburn, Karlson, Bederson**, *A review of overview+detail, zooming, and focus+context interfaces* (ACM Computing Surveys, 2008) | Overview+detail interfaces put the overview and the detail in separate places on screen (a spatial separation). | The progression (overview) and the selected chord's widgets (detail) are separate areas that are shown together. |
| **Nielsen**, heuristic 6: *recognition rather than recall*; **progressive disclosure** (Nielsen, 2006) | Keep objects, actions and options visible. Move advanced or rarely used features to a secondary screen. | Frequent actions are always visible: Add, Replace, Delete, the instrument and tuning. Rarer ones go one tap away: insert after, move, length and transpose in "⋯" on narrow screens; key details in "Why this key". |
| **Material Design 3 / Android** — window size classes and canonical layouts | Compact (< 600 dp) uses a bottom navigation bar, medium uses a navigation rail, and expanded shows panes side by side (list-detail / supporting pane). | Phone: bottom bar. Tablet / small window: rail plus a pinned pane. Desktop: every pane visible. |

Sources: Few — perceptualedge.com, uxmatters.com/mt/archives/2007/04/book-review-information-dashboard-design.php ·
NN/g — nngroup.com/articles/scrolling-and-attention, nngroup.com/articles/interaction-cost-definition,
nngroup.com/articles/ten-usability-heuristics · Scarr et al. — doi.org/10.1561/1100000046, doi.org/10.1145/2470654.2466430 ·
Gutwin et al. — graphicsinterface.org/proceedings/gi2020/gi2020-22 · Shneiderman — hdl.handle.net/1903/5784 ·
Cockburn et al. — doi.org/10.1145/1456650.1456652 · Android canonical layouts — developer.android.com/guide/topics/ui/layout/canonical-layouts

## The layouts

The layout is chosen from the window's **width and height** (`MainView.ModeFor`). The same rules apply to a desktop
window and to a phone.

| Layout | When | What is on screen |
|---|---|---|
| **Workstation** | ≥ 1180 × 620 | Key and Progression on top. Below: Shape, Piano + score, Theory. On tall windows (work area ≥ 560 px, e.g. 1440 × 960) the Fretboard is shown under the piano. On shorter ones, Piano and Fretboard take turns behind two tabs. |
| **Stacked, portrait** | 700–1179 wide, ≥ 1000 tall (portrait tablets) | Progression across the top; Key and Shape on the left, Theory on the right; Piano / Fretboard tabs at the bottom. |
| **Stacked** | 700–1179 wide, 560–999 tall (small windows, landscape tablets) | Key and Progression on top. Below: a **navigation rail**, Shape pinned when there is room (≥ 1014 px wide), and one more widget chosen in the rail. |
| **Side** | ≥ 700 wide, < 560 tall (phone on its side) | The progression (symbol-only tiles, 2 columns) on the left, then the rail, then the chosen widget. The Key gets its own page. |
| **Phone** | < 700 wide | The progression (symbol-only tiles) on top, one widget below, a **bottom navigation bar** (Key · Shape · Keyboard · Fretboard · Theory). |

Inside the widgets:

* **Progression:** the bars page ‹ 1 / 2 › and always show the page with the selected bar. When the widget is narrow,
  the rarer actions go into "⋯". Double-click a bar to replace it.
* **Shape:** a **Shape | All N** switch. *Shape* is one large diagram (‹ 1 / 24 › steps through the shapes). *All N* is
  a paged grid of every shape; choosing one returns to *Shape*. On short, wide screens the caption goes beside the
  diagram.
* **Piano:** the keys take at most about a third of the widget's height. The staff sits beside the hands list; in a
  narrow widget they take turns (**Score | Hands**) and the staff grows to fill its tab.
* **Theory:** **Chord | Scales | Next** tabs. *Chord* shares its height between the notes and "add a note". Each gets
  what it needs when both fit, or a share in proportion to its length when not, and both page.
* **Key:** detection details are behind "Why this key"; choosing a key yourself is behind "Set the key". On a key page
  of its own (phones, side layout) the details are shown inline and page.
* **Fretboard:** given extra height, the strings spread apart (up to 1.5×) instead of leaving a blank area.

## The window

On Windows the top bar **is** the title bar: there is no separate grey caption strip. The minimize / maximize / close
buttons sit at its right end. Its empty areas drag the window (Avalonia 12 `WindowDecorationProperties.ElementRole`).
Its buttons keep working as buttons. A maximized window keeps its content on screen (`OffScreenMargin`).

## How it is enforced

`tests/Tonnetz.App.Tests` renders the real views at 10 sizes, from 1920 × 1080 down to 360 × 780 and including
915 × 412 landscape. For each size it opens every page of every navigation, every tab and the all-shapes grid, with
guitar, bass and piano, plus a stress case with long chord names and 20 bars. It fails on:

* any **scroll viewer** in our markup;
* any element **outside its parent** (cut off), including a list item that doesn't fit on its page;
* sibling **overlaps**, and text that is **clipped** without an ellipsis;
* a widget that gets **less height than it needs** from the frame.

The latest run checked 273 screens, all clean.
