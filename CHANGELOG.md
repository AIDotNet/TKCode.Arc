# Changelog

All notable changes to TKCode.Arc are listed here. Versions follow [Semantic Versioning](https://semver.org/);
from 1.0.0 on, breaking API changes come only with a new major version. Earlier `-preview` versions could change the API between releases.

NuGet packages published with each release: `TKCode.Arc`, `TKCode.Arc.Core`, `TKCode.Arc.Foundation` (from 0.3.2),
`TKCode.Arc.Markdown` and `TKCode.Arc.Highlighting` (from 1.1.1), `TKCode.Arc.Fonts`, `TKCode.Arc.Icons.Lucide`, `TKCode.Arc.Blocks`, `TKCode.Arc.AdvancedCharts`, `TKCode.Arc.Special`,
`TKCode.Arc.Workflow`, `TKCode.Arc.Dock` (from 0.4.0-preview.2), `TKCode.Arc.Themes.Pixel`, `TKCode.Arc.Themes.Corners`, `TKCode.Arc.Mobile`, `TKCode.Arc.Terminal`, `TKCode.Arc.Audio`,
`TKCode.Arc.Audio.Native`, `TKCode.Arc.Audio.Browser`, `TKCode.Arc.Templates` (from 0.4.0-preview.6), `TKCode.Arc.Pdf`, `TKCode.Arc.Pdf.Native` and `TKCode.Arc.Pdf.Browser` (from 1.0.0), `TKCode.Arc.Video`, `TKCode.Arc.Video.Native` and `TKCode.Arc.Video.Browser` (from 1.1.0-preview.1), `TKCode.Arc.Ribbon` (from 1.2.0), `TKCode.Arc.StreamMark`, `TKCode.Arc.StreamMark.TextMate`, `TKCode.Arc.StreamMark.RaTeX` and `TKCode.Arc.StreamMark.Mermaid` (from 1.3.0-preview.3), `TKCode.Arc.Editor`, `TKCode.Arc.Editor.Controls` and `TKCode.Arc.Editor.Lsp` (from 1.3.2-preview.1), `TKCode.Arc.QrCode` (from 1.3.2-preview.8), `TKCode.Arc.Monarch`, `TKCode.Arc.DataGrid`, `TKCode.Arc.RichTextEditor`, `TKCode.Arc.Special.Ai`, `TKCode.Arc.Blocks.Core`, `TKCode.Arc.Blocks.App`, `TKCode.Arc.Blocks.Ai`, `TKCode.Arc.Blocks.Analytics`, `TKCode.Arc.Blocks.Screens` and `TKCode.Arc.Blocks.Marketing` (from 1.3.3-preview.11), `TKCode.Arc.GradientMesh` (from 1.3.3-preview.12).
Also, as previews that follow the main version: `TKCode.Arc.Graphics3D`, `TKCode.Arc.Graphics3D.WebGpu`, `TKCode.Arc.Graphics3D.Controls` and
`TKCode.Arc.Graphics3D.Browser` (from 1.2.0-preview.3).

## 1.3.5 - 2026-12-21

Stable release of 1.3.5, consolidating `1.3.5-preview.1` through `1.3.5-preview.3`. (`1.3.5-preview.3` was tagged in git but not published to NuGet.org due to a transient CI fetch failure, so `1.3.5` is the first NuGet release carrying those changes.) No breaking API changes.

### Added

- **Streaming text reveal effects & pacing (`TKCode.Arc.StreamMark`, `TKCode.Arc.Markdown`)**: added `RevealUnit` (`Character`, `Word`, `Phrase`) and `StreamPacerOptions.Unit`, `StreamRevealEffect` (`None`, `Fade`, `SoftEdge`, `Decode`, `PixelTrail`, `BlurIn`, `Rise`), `StreamRevealOptions`, `MarkdownStream.Reveal`, `StreamingState.Reveal`, new `MarkdownStream` / `MarkdownServices.CreateStream` overloads, and `Markdown.RevealEffect` / `Markdown.RevealOptions` / `Markdown.RevealUnit` with automatic `ArcMotionLevel.Reduced` and `ArcMotionLevel.Off` fallbacks — all rendered on the composition thread with NativeAOT compatibility.
- **`ArcWindow` F11 full screen (`TKCode.Arc`)**: added `IsFullScreenShortcutEnabled` (default `true`) so pressing F11 toggles between `WindowState.FullScreen` and the previous `Normal` or `Maximized` state unless a child control handles F11 first ([#275](https://github.com/AIDotNet/TKCode.Arc/issues/275), PR #276).
- **`Table` virtualized inline row details (`TKCode.Arc`)**: added `RowDetailsTemplate`, `RowDetailsVisibilityMode` (`Collapsed`, `VisibleWhenExpanded`, `Visible`), `ShowRowExpander`, `CanExpandRowSelector`, `ExpandedRowKeys`, `IsRowExpanded` / `ExpandRow` / `CollapseRow` / `ToggleRowDetails` / `ExpandAllRows` / `CollapseAllRows`, and `RowDetailsVisibilityChanged`, preserving expansion across sorting and source updates via `RowKeySelector` ([#273](https://github.com/AIDotNet/TKCode.Arc/issues/273)).

### Fixed

- **`StreamMark` reveal rendering & layout (`TKCode.Arc.StreamMark`)**: invalidated arrange alongside measure in `TextSegmentView.InvalidateLayout` when `IsDocumentTail` is true so wrapped lines 2+ refresh `TailFade`, and refined `SoftEdge` chromatic decay, `BlurIn`/`Rise` two-ring Gaussian glyph blur (`BlurRadius = 2.0`, `RiseDistance = 6`, `BlurIn = 420 ms`), `PixelTrail` mosaic hold/upward particles, and `Decode` fallback glyph contrast.
- **`Avatar` & `AvatarGroup` (`TKCode.Arc`)**: separated `PART_Clip` with a concentric inner corner radius inside `AvatarTheme` so photos never bleed over `BorderThickness` rings, and updated `AvatarGroupSlot` to match the active corner radius preset including `ArcCornerStyle.Square` ([#271](https://github.com/AIDotNet/TKCode.Arc/issues/271)).
- **`ChatThread` (`TKCode.Arc.Markdown`)**: replaced the default `VirtualizingStackPanel` with `ChatThreadStackPanel` using per-item cached heights, font-calibrated estimates, and a shared prefix-sum table to eliminate scrollbar thumb jitter on long mixed-height up-scrolls; fixed NaN `_ownOffset` comparisons and recycled-container invalidation ([#272](https://github.com/AIDotNet/TKCode.Arc/issues/272)).
- **`FieldFrame` (`TKCode.Arc`)**: replaced `PART_Border` with `FieldFrameBorder` using centered analytic `RoundedRect` strokes and a subtle outer focus halo on `:focus-active`, eliminating rounded-arc aliasing while keeping square and pixel borders crisp ([#274](https://github.com/AIDotNet/TKCode.Arc/issues/274)).
- **`RaceBarChart` (`TKCode.Arc.AdvancedCharts`)**: invalidated measure in `RaceBarStage.OnTextChanged()` so deferred palette notifications (and text/formatter changes) re-measure and rebuild the legend instead of leaving `LegendCount` at `0` until the next render pass.

### Performance

- **`TailFade` & `StreamPacer` (`TKCode.Arc.StreamMark`)**: bounded per-character effect slots to the active trailing window, replaced per-character `HitTestTextRange` allocations with sequential `TextLine.GetDistanceFromCharacterHit` scans, added ref-counted `DecodeGlyphPool`, quantized ephemeral tinted brush cache entries, and added ASCII fast paths in word/phrase scanning.

## 1.3.5-preview.3 - 2026-12-18

A patch preview adding `ArcWindow` F11 full-screen toggling and virtualized inline `Table` row details, and fixing `Avatar` / `AvatarGroup` concentric clipping and corner rings, `ChatThread` virtualized scroll extent stability, and `FieldFrame` smooth rounded border rendering. No breaking API changes. Install it with `--version 1.3.5-preview.3` (or `--prerelease`).

### Added

- `ArcWindow` (`TKCode.Arc`): `IsFullScreenShortcutEnabled` (default `true`): pressing F11 toggles the window between `WindowState.FullScreen` (filling the whole display, over the taskbar) and its previous `Normal` or `Maximized` state ([#275](https://github.com/AIDotNet/TKCode.Arc/issues/275)). A control inside the window that handles F11 first keeps the key, and the shortcut can be turned off when the app assigns F11 itself.
- `Table` (`TKCode.Arc`): virtualized inline row details via `RowDetailsTemplate`, `RowDetailsVisibilityMode` (`Collapsed`, `VisibleWhenExpanded`, `Visible`), `ShowRowExpander`, `CanExpandRowSelector`, `ExpandedRowKeys`, `IsRowExpanded` / `ExpandRow` / `CollapseRow` / `ToggleRowDetails` / `ExpandAllRows` / `CollapseAllRows`, and `RowDetailsVisibilityChanged` ([#273](https://github.com/AIDotNet/TKCode.Arc/issues/273)). Expansion state follows `RowKeySelector` across sorting and source updates, collapsed rows instantiate zero details templates, and clicking the chevron or details area never triggers row selection.

### Fixed

- `Avatar` & `AvatarGroup` (`TKCode.Arc`): separated an inner zero-border clipping container (`PART_Clip`) with concentric inner corner radius inside `AvatarTheme` so photos never paint over `BorderThickness` rings along diagonals, and updated `AvatarGroupSlot` to draw its 1px outer ring from the active corner radius so `ArcCornerStyle.Square` renders crisp square rings ([#271](https://github.com/AIDotNet/TKCode.Arc/issues/271)).
- `ChatThread` (`TKCode.Arc.Markdown`): replaced `ChatThreadList`'s default `VirtualizingStackPanel` with `ChatThreadStackPanel`, which caches per-item measured heights keyed by row identity, uses font-calibrated estimates for unmeasured rows, and shares one exact prefix-sum table between `Extent` and offset-to-index mapping to eliminate scrollbar thumb jitter on long mixed-height up-scrolls ([#272](https://github.com/AIDotNet/TKCode.Arc/issues/272)). Also fixed NaN `_ownOffset` comparisons in `OnScrollChanged` and full ancestor measure invalidation on recycled message containers.
- `FieldFrame` (`TKCode.Arc`): replaced `PART_Border` with `FieldFrameBorder` to render uniform rounded borders via centered analytic `RoundedRect` pen strokes with a subtle low-opacity outer focus halo on `:focus-active`, eliminating 1px rounded-arc aliasing while keeping square and pixel borders sharp ([#274](https://github.com/AIDotNet/TKCode.Arc/issues/274)).

## 1.3.5-preview.2 - 2026-12-15

A patch preview fixing multi-line `TailFade` layout invalidation and significantly improving visual fidelity and distinctiveness across all five streaming text reveal effects (`SoftEdge`, `Decode`, `PixelTrail`, `BlurIn`, `Rise`) in `TKCode.Arc.StreamMark`. No breaking API changes. Install it with `--version 1.3.5-preview.2` (or `--prerelease`).

### Fixed

- `TextSegmentView` (`TKCode.Arc.StreamMark`): invalidated arrange alongside measure in `InvalidateLayout` when `IsDocumentTail` is true so incremental text appended onto wrapped lines 2+ (where `DesiredSize` no longer changes) still runs `ArrangeOverride` and refreshes `TailFade`.
- `TailFade` & `StreamRevealOptions` (`TKCode.Arc.StreamMark`):
  - **SoftEdge**: switched leading chromatic gradient from aggressive `1 - EaseOutCubic` attenuation to spatial-first quadratic decay (`SoftEdgeBaseHue = 248`, `EffectiveDuration = 380 ms`) with higher-saturation tinting and soft tip-only opacity falloff so the violet → magenta → coral wave stays vivid in both light and dark themes.
  - **BlurIn** & **Rise**: upgraded Gaussian glyph convolution to a 9-tap / 13-tap two-ring isotropic kernel (spanning `±2.15σ`, 10% center weight) with gentler decay curves (`BlurRadius = 2.0`, `RiseDistance = 6`, `BlurIn = 420 ms`), eliminating near-sharp fallback that previously looked identical to plain `Fade`.
  - **PixelTrail**: held real-glyph materialization until `linear > 0.36` so the leading edge renders crisp pixel mosaic blocks (`420 ms`), and launched shedding particles from the upper rim upward above the line rather than over settled strokes.
  - **Decode**: added `Typeface.Default.GlyphTypeface` fallback when text runs lack `'a'` and tuned stand-in contrast (`380 ms`).

## 1.3.5-preview.1 - 2026-12-15

A patch preview adding multi-style streaming text reveal effects (`SoftEdge`, `Decode`, `PixelTrail`, `BlurIn`, `Rise`) and pacing granularity (`Character`, `Word`, `Phrase`) to `TKCode.Arc.StreamMark` and `TKCode.Arc.Markdown`, all rendered on the composition thread with full NativeAOT compatibility. No breaking API changes. Install it with `--version 1.3.5-preview.1` (or `--prerelease`).

### Added

- `StreamMark` pacing granularity (`TKCode.Arc.StreamMark`): added `RevealUnit` (`Character`, `Word`, `Phrase`) and `StreamPacerOptions.Unit` to align streamed releases to grapheme clusters, English/CJK word boundaries (preserving decimal/identifier dots like `3.14` and `foo.bar`), or clause/phrase punctuation with lag/length fallbacks and `Flush()` bypass.
- `StreamMark` tail reveal effects (`TKCode.Arc.StreamMark`): added `StreamRevealEffect` (`None`, `Fade`, `SoftEdge`, `Decode`, `PixelTrail`, `BlurIn`, `Rise`), `StreamRevealOptions` (full tunable parameters for edge width, tint, hue span/base, decode tail/flicker/strength, pixel trail width/size/tone/particles, blur radius, rise distance, and per-effect default durations), `MarkdownStream(StreamPacerOptions?, bool, StreamRevealOptions?, MarkdownProfile?)`, `MarkdownStream.Reveal`, `MarkdownServices.CreateStream(StreamPacerOptions?, bool, StreamRevealOptions?)`, and `StreamingState(StreamRevealOptions)` / `StreamingState.Reveal` with live mid-stream switching.
- `Markdown` reveal integration (`TKCode.Arc.Markdown`): added `Markdown.RevealEffect`, `Markdown.RevealOptions`, and `Markdown.RevealUnit` styled properties forwarding to owned streams, with automatic `ArcMotionLevel.Reduced` (short opacity fade or off) and `ArcMotionLevel.Off` (`None`) fallbacks.

### Performance

- `TailFade` & `StreamPacer` (`TKCode.Arc.StreamMark`): bounded per-character effect slots to the active trailing window (coalescing high-TPS burst prefixes into bounded fade pieces), eliminated per-character `HitTestTextRange` allocations via sequential `TextLine.GetDistanceFromCharacterHit` scans, pre-resolved slot foreground colors/luminance on the UI thread, introduced an atomic ref-counted `DecodeGlyphPool`, added adaptive 5-tap/9-tap Gaussian glyph blur with single-pass inline-code background drawing, quantized ephemeral tinted brush cache entries to curb 120 Hz churn, and added ASCII fast paths in `StreamPacer` word/phrase scanning.

## 1.3.4 - 2026-12-14

Stable release of 1.3.4, consolidating `1.3.4-preview.1` through `1.3.4-preview.6` together with an engine-to-UI performance and memory optimization pass across the Monaco code editor (`TKCode.Arc.Monarch`, `TKCode.Arc.Editor`, `TKCode.Arc.Editor.Controls`). No breaking API changes.

### Highlights

- **New components**: `ServerRack` (`TKCode.Arc.Special`), `DateTimePicker` and `Calendar` fast year/month quick-pick (`TKCode.Arc`), and `VirtualizingUniformWrapPanel` + `LazyValueField` (`TKCode.Arc`) for high-density live parameter screens.
- **Monaco code editor extreme performance & memory pass (`TKCode.Arc.Monarch`, `TKCode.Arc.Editor`, `TKCode.Arc.Editor.Controls`)**: 5.7× faster full C# tokenization with −79% token storage memory, −57.5% total steady-state engine memory overhead, 76.9× faster multi-instance `CodeEditor` construction with −77% per-instance heap, 4.4–5.0× faster keystrokes, 4.2× faster warm scrolling, and 7.8–12.5× faster `DiffEditor` rendering and mode toggling (details below).
- **Library-wide rendering, theme & template optimization pass**: `TreeTable` virtualization & row pooling, `CommentThread`/`Input`/`Field` lazy template parts (−40% visual nodes and −61% `DynamicResource` subscriptions on plain `Input`), zero-allocation `MotionValue<T>.Start(...)`, theme-switch coalescing across `ArcMotion`/`ArcThemeManager`/`ArcThemeScope`, and cached bitmap/SDF rendering across `GradientMesh`, `ServerRack`, `AdvancedCharts`, `Special`, `Blocks.*`, and `Mobile`.
- **Control & reliability improvements**: `FluidTabControl` `SelectedItemBackground`/`SelectedItemForeground`, `ToastStack` bounded scrollable content, `Tabs` scrollable `Grid` layout, `ModalBackdrop` 96-DPI `VisualBrush` capture and theme-switch recapture, `StreamMark` surrogate-pair & `\r\n` boundary hardening, and updated `TextMateSharp 3.0.1` / `Svg.* 5.2.5` / template dependencies.

### Performance

- **Monarch tokenizer (`TKCode.Arc.Monarch`)**: added 128-entry ASCII first-character rule dispatch tables and zero-allocation span fast matchers (`MonarchFastMatch`) for whitespace, numbers, character classes, identifiers, literals, and line-tail rules; replaced per-keyword locks with lock-free copy-on-write snapshots (`GetAlternateLookup<ReadOnlySpan<char>>` on .NET 9+); added a 32-slot reference-equality token emit cache, unchanged-stack return short-circuiting, and zero-allocation `TokenizeEncodedInto` buffering — speeding up 74K-line C# full tokenization from `857 ms` to `150 ms` (5.73× faster).
- **Compact token & state storage (`TKCode.Arc.Editor`)**: rewrote `ContiguousTokensStore` to store per-line 64-bit `ulong` descriptors (zero GC references) with zero-slab inline single-token lines and 2-byte-per-token `(endOffset, paletteIdx)` 64 KB non-LOH byte slabs with automatic compaction, and interned `TokenizationStateStore` lines as 2-byte `ushort` state-pool indices — reducing 74K-line tokenization memory from `+14.57 MB` to `+3.03 MB` (−79.2%).
- **Bracket AST, Identity ViewModel & edit path (`TKCode.Arc.Editor`)**: added 8-way `EightWayListAstNode` packing, cached empty bracket pairs, index-based AST traversal, and closure-free reusable-node lookup (−35.5% Bracket AST memory, 1.94× faster); added a lazy zero-allocation identity mode in `ViewModelLinesFromProjectedModel` when wrapping/hidden areas/injected text are absent (`1.93 MB` → `30 KB`, −98.4%); and added fast paths across `PieceTreeBase`, `PieceTreeTextBuffer`, `TextChange`, `EditStack`, `PrefixSumComputer`, and `IntervalTree` (10,000 edits `106 ms` → `59 ms`, 200-cursor edits `26.9 ms` → `10.0 ms`).
- **Multi-instance startup, rendering & DiffEditor (`TKCode.Arc.Monarch`, `TKCode.Arc.Editor`, `TKCode.Arc.Editor.Controls`)**: eliminated O(N²) `LanguageService.RebuildMaps()` and introduced a shared immutable `BuiltInLanguageCatalog` with on-demand `TokenizationRegistry` fallback resolution; prebuilt immutable core/editor command and OS-decoded keybinding tables with permanent registration fast paths, lazy `CodeEditorAction` materialization, and cached immutable Arc `TokenTheme`s — cutting 10-editor construction from `86.9 ms` to `1.13 ms` (76.9×) and per-editor heap from `815 KB` to `187 KB` (−77.1%).
- **Zero-allocation warm scroll & ViewZone virtualization (`TKCode.Arc.Editor.Controls`)**: added a reusable `CodeEditorLineColors` probe in `CodeEditorTextCache` and lightweight `ViewportLineRenderInfo` identity queries so warm scroll frames allocate zero color arrays on cache hits (`4.45 ms` → `1.06 ms/frame`, 4.20×); batched `ChangeViewZones` whitespace and child-collection mutations and virtualized off-screen view-zone controls in `CodeEditorWidgetHost` (`DiffEditor` 1,500-line compute+render `209 ms` → `16.7 ms`, `side-by-side <-> inline` `376 ms` → `48.5 ms`, 7.75×); increased large-document `Text` sync coalescing to 200 ms (40K-line keystrokes `50.1 ms` → `11.3 ms`, alloc −41.9%); and guarded detached font property resets from rebuilding `ViewModel`.

## 1.3.4-preview.6 - 2026-12-13

A patch preview adding `VirtualizingUniformWrapPanel` and `LazyValueField` for high-density live parameter screens, fixing `Dialog` backdrop blur artifacts and stale backgrounds during theme switches, hardening `StreamMark` narrow-table streaming boundaries, and completing the deeper lazy template-part optimization pass across `Input` and the `Field` family. No breaking API changes. Install it with `--version 1.3.4-preview.6` (or `--prerelease`).

### Added

- `VirtualizingUniformWrapPanel` (`TKCode.Arc`): added a responsive multi-column `VirtualizingPanel` (`UseVirtualizingUniformWrapPanel()`, `VirtualizingUniformWrapPanelTokens`) driven by `EffectiveViewportChanged` with container recycling, adaptive (`MinItemWidth`, `MinColumns`, `MaxColumns`) or fixed (`Columns`) column layouts, uniform `ItemHeight`, `OverscanRows`, 2D keyboard navigation, and shared outer `ScrollViewer` support for grouped parameter/card grids (#264, PR #270).
- `LazyValueField` (`TKCode.Arc`): added a zero-editor-at-rest value field (`UseLazyValueField()`, `LazyValueFieldTokens`, `LazyValueCommitMode`, `LazyValueChangedEventArgs`, `LazyValueCommittedEventArgs`, `LazyValueFieldEditContext`) that renders lightweight display text while idle, lazily mounts a default editor or custom `EditorTemplate` only while editing, supports `Immediate`/`Deferred` batch commit (`IsDirty` / `:dirty`, `Commit()`, `Revert()`), defaults `AnimateExternalUpdates` to `false` for 1 Hz polling while protecting active edits and dirty drafts, and provides an `IsReadOnly` fast path (#264, PR #270).

### Fixed

- `ModalBackdrop` / `Dialog` (`TKCode.Arc.Core`): switched backdrop capture from 48-DPI `RenderTargetBitmap.Render` to a 96-DPI `VisualBrush` scaled capture over resolved ancestor window opaque background fills, eliminating Avalonia.Skia non-96-DPI `_postTransform` ghosting/doubled edges and sharp-text bleed-through behind blurred dialogs (#265, PR #267).
- `ModalStack` / `ModalPresence` / `ThemeSwitcher` (`TKCode.Arc.Core`, `TKCode.Arc`): subscribed `ModalStack` to `ArcThemeManager.StateChanged`, `ActualThemeVariantChanged`, and `ResourcesChanged` to recapture `ModalBackdrop` on theme switches (including a settle recapture after `ArcBrushTransition` completes), invalidated cached `ReduceTransparency`, raised `ThemeSwitcherSnapshot` `ZIndex` above open modal hosts, and synchronized backdrop refresh before playing the reveal transition (#266, PR #267).
- `StreamMark` (`TKCode.Arc.StreamMark`): replaced `Rune.GetRuneAt` with bounded `Rune.DecodeFromUtf16` (and backed `FirstDifference` off trailing high surrogates) so streamed chunks split mid-surrogate pair no longer throw `ArgumentException`, and backed `TextRunCache.InvalidateFrom` across `\r\n` boundaries on shrink/split (#263, PR #268).

### Performance

- `Input` / `Field` / `FieldFrame` / `FieldTextBox` (`TKCode.Arc`): added opt-in `FieldLayout` chrome management so `PART_Label`, `PART_Description`, and `PART_Error` instantiate only on first non-empty text across `Field`, `Input`, `PasswordField`, `Textarea`, `SearchField`, `SearchBox`, and `PasswordStrength`; deferred `PART_Prefix` / `PART_Suffix` presenters and `AffixSpacing` binding in `FieldFrame` until non-null; lazily created `PART_Placeholder` (removing the per-instance `MultiBinding` and converters); and trimmed redundant per-instance `DynamicResource` setters—cutting a plain `Input` from 15 to 9 visual-tree descendants (−40%) and from 28–29 to 11 active `DynamicResource` subscriptions (−61%) (#256, PR #269).

## 1.3.4-preview.5 - 2026-12-11

A patch preview adding `DateTimePicker` and `Calendar` year/month quick-pick, capping and scrolling long `ToastStack` notification bodies, switching `Tabs` to a `Grid` layout for scrollable tab pages, and trimming per-instance `FieldMessage` and `Input`/`Field` template overhead. No breaking API changes. Install it with `--version 1.3.4-preview.5` (or `--prerelease`).

### Added

- `DateTimePicker` (`TKCode.Arc`): added the standalone `DateTimePicker` control (`UseDateTimePicker()`, `DateTimePickerTokens`, `DateTimePickerSelectedDateTimeChangedEventArgs`) combining a `Calendar` and 12/24-hour `TimePicker`-style rolling columns, supporting `Minute`/`Second` precision, `MinuteStep`/`SecondStep`, `MinDateTime`/`MaxDateTime` boundary time clamping, `DisabledDates`, `DayDecorationProvider`, `Now`/`Clear`/`Confirm` draft workflow, responsive side-by-side and `:stacked` layouts, rolling text display/parsing, and `en-US`/`zh-CN`/`zh-TW` localization (#254, PR #261).
- `Calendar` (`TKCode.Arc`): added fast year/month quick-pick (`CalendarViewMode` `Day`/`Month`/`Year`, `Calendar.ViewMode`, `PART_MonthButton`/`PART_YearButton`/`PART_DecadeTitle`/`PART_QuickPick` with `:year-first` culture-aware header ordering, view-scoped prev/next stepping and `MinDate`/`MaxDate` disabling, 3×4 quick-pick grid, full keyboard navigation and `Escape` step-back, `MotionValue<double>` view transitions, and label properties) (#254, PR #261).

### Changed

- `DatePicker` (`TKCode.Arc`): opening the popup now resets `Calendar.ViewMode` to `CalendarViewMode.Day`, and `Escape` steps back from `Month`/`Year` quick-pick views before dismissing the popup (#254, PR #261).
- `ToastStack` (`TKCode.Arc`): added `ToastStackTokenKind.MaxContentHeight` (default `240` px) and wrapped toast copy in a vertically scrollable `ScrollViewer` (`PART_Scroll`) so long notification bodies cap and scroll inside the card instead of stretching past the window edge (PR #260).
- `Tabs` (`TKCode.Arc`): switched the root layout panel in `TabsTheme` from a vertical `StackPanel` to a `Grid` (`RowDefinitions="Auto,*"`) so scrollable tab pages inside bounded parents receive a finite viewport height and scroll out of the box (#256).

### Performance

- `Input` / `Field` / `FieldMessage` (`TKCode.Arc`): lazily allocate internal segment/glyph collections and fast-path empty measure in `FieldMessage`, replaced `PART_Label` `MultiBinding` with `HasVisibleLabel` direct-property `TemplateBinding`, and removed redundant inherited `DynamicResourceExpression` setters on `PART_Label` and `FieldMessage` across `Input`, `PasswordField`, `Textarea`, `SearchField`, `SearchBox`, `PasswordStrength`, and `Field` (#256).

## 1.3.4-preview.4 - 2026-12-10

A patch preview adding `SelectedItemBackground` and `SelectedItemForeground` to `FluidTabControl`, fixing shared localization catalog discovery during selective registration and `UseArcAuto()`, and updating StreamMark and template package dependencies. No breaking API changes. Install it with `--version 1.3.4-preview.4` (or `--prerelease`).

### Added

- `FluidTabControl` (`TKCode.Arc`): added `SelectedItemBackground` and inherited `SelectedItemForeground` properties matching `Tabs`, binding the gliding selection highlight (`PART_SelectionHighlight`) to `SelectedItemBackground` (theme default `AccentSubtle`, keeping the `Accent` indicator bar) and coercing selected `FluidTabItem.Foreground` across hover, press, and selection changes (#257, PR #258).

### Fixed

- Selective registration & `UseArcAuto()` (`TKCode.Arc.Foundation.Generators`): indexed `[LanguageCatalog]` enums and same-run generated localization/token types and extended XAML markup-extension scanning for nested `{...}`, `{x:Static ...}`, and prefixed markup extensions such as `{arc:PickerLangResource ...}`, so `UseCalendar()`, `UseDatePicker()`, `UseDateRangePicker()`, `UseTimePicker()`, `UsePickers()`, and `UseArcAuto()` now invoke `RegisterShared_Pickers_Shared()` and register `PickerLangResources.Catalog` (#255, PR #259).

### Changed

- Dependencies (`TKCode.Arc.StreamMark.TextMate`, `TKCode.Arc.StreamMark.Mermaid`, `TKCode.Arc.Templates`, tests): upgraded `TextMateSharp` and `TextMateSharp.Grammars` from `2.0.5` to `3.0.1` (switching to the managed `GregsEx` engine and updating `THIRD-PARTY-NOTICES.md` and StreamMark docs/tests), `Svg.Model` / `Svg.Custom` / `ShimSkiaSharp` / `Svg.SceneGraph` from `5.2.4` to `5.2.5`, `Microsoft.NET.Test.Sdk` to `18.13.0`, `xunit.runner.visualstudio` to `4.0.2`, and template `Microsoft.Extensions.DependencyInjection` defaults to `11.0.1` (`net10.0`+) / `10.0.16` (`net8.0`).

## 1.3.4-preview.3 - 2026-12-09

A patch preview delivering a library-wide rendering, virtualization, theme-switching, and memory-leak optimization pass across 137 source files in `Foundation`, `Core`, `TKCode.Arc`, `AdvancedCharts`, `Editor.Controls`, `Markdown`, `Highlighting`, `DataGrid`, `GradientMesh`, `Special`, `Special.Ai`, `Blocks.*`, and `Mobile`. No existing public API changes. Install it with `--version 1.3.4-preview.3` (or `--prerelease`).

### Fixed

- `MrrWaterfall` (`TKCode.Arc.Blocks.Analytics`): fixed a memory leak where every instance subscribed to a shared static default `MrrWaterfallLabels` instance and never unsubscribed from label, source collection, or period change events on visual-tree detach.
- Timer lifecycle (`TKCode.Arc`, `TKCode.Arc.Special`, `TKCode.Arc.Special.Ai`): `CopyButton` now stops its reset countdown and resets state on visual-tree detach; `PixelMascotLoop` lazily creates its timer on first observation with a weak self-stopping handler instead of starting an unowned `DispatcherTimer` in its constructor; `CoverFlowStage` stops `_wheelRest` on visual-tree detach.

### Performance

- **Theme & motion engine (`TKCode.Arc.Foundation`, `TKCode.Arc.Core`)**:
  - `ArcMotion.OnSourceChanged` now skips allocating a tracking snapshot and refreshing all tracked controls when the resolved `MotionMode` did not change (eliminating redundant full-tree motion walks on Light↔Dark, accent, density, and language switches).
  - `ArcThemeManager` skips redundant `RequestedThemeVariant` writes and preserves valid cached non-active scope dictionaries across appearance-only, density-only, and identical-state applies; `ArcThemeScope` suppresses redundant `RaiseResourcesChanged()` notifications when the backing provider did not change.
  - Replaced 113 fire-and-forget `_ = MotionValue<T>.AnimateTo(...)` calls with zero-allocation `MotionValue<T>.Start(...)` across 33 interactive controls in `TKCode.Arc` (`Buttons`, `Toggles`, `Sliders`, `Navigation`, `Menus`, `Cards`, `Overlays`), and cached static constant parses in `FileDropzoneToken` and `TreeViewToken`.
- **Tables, selects, search, and activity (`TKCode.Arc`, `TKCode.Arc.DataGrid`)**:
  - `TreeTable`: implemented `EffectiveViewportChanged` viewport virtualization with overscan and row pooling in `TreeTableRowsHost`, replaced dual O(N²) reconcile loops with O(N) reconciliation, lazily created `ArcSpinner` only while loading, slimmed `TreeTableRow` cell wrappers, and coalesced palette updates in place (cutting 500-row visual nodes from 1,330 to 183, expand/collapse allocations by 6.3×, and theme-switch allocations from 82.8 MB to 2.4 MB).
  - `Table`: split color vs. font property updates and coalesced `UpdatePalette()` so color-only theme switches no longer re-measure wrapping rows (3.5× faster 2,000-row theme switches).
  - `CommentThread`: lazily constructed on-demand hover/focus actions, reaction bar, edit/confirm/picker auto-height wrappers, and reply subtrees, added O(N) child sync and an `@`-absent fast path in `CommentThreadBody` (halving 80-comment visual nodes from 5,614 to 2,794 and mount allocations from 64.6 MB to 30.8 MB).
  - `ExpandingSearch`: replaced full row destruction on every keystroke with pooled rows/sections, a single shared palette, and bounded top-K bucket ranking.
  - `Select` & `Combobox`: cached popup width measurements keyed by source version with a zero-allocation `GlyphTypeface` ASCII pre-screen (measuring only the top 4 widest candidates instead of up to 400 `TextLayout`s), in-place dynamic refresh, and zero-allocation ASCII query matching.
  - `DataGrid`: optimized bulk `RemoveRows` to delete known row indices in descending O(1) order instead of repeated `list.IndexOf`.
- **Charts, editor, markdown, and highlighting (`TKCode.Arc`, `TKCode.Arc.AdvancedCharts`, `TKCode.Arc.Editor.Controls`, `TKCode.Arc.Markdown`, `TKCode.Arc.Highlighting`)**:
  - `ChartsBPalette`: coalesced 27 individual resource subscriptions into a single render-priority notification per theme switch, and stopped animated `WaffleGrid`/`SlopeChart` frames from thrashing bounded brush/pen caches.
  - `Beeswarm`: replaced worst-case O(N³) circle-packing neighbor checks with exact O(K log K) 1D forbidden-interval merging and pre-resolved per-frame series brushes (5.7× faster redraws, 5.5× faster theme switches).
  - `SankeyFlow`: guarded unconditional `PushOpacity` save-layers and added a 96-DPI `RenderTargetBitmap` static flow cache for settled ribbons and nodes.
  - `RealtimeStream`: added pixel-bucket min-max decimation, `PenLineJoin.Bevel` for thin strokes, lazy/deduplicated value ticks, an O(1) incremental range fast path, and clipped edge-label fades.
  - `CodeEditor` & `DiffEditor`: moved off-screen background tokenization onto a frame-paced `DispatcherTimer` (paused on detach) so Mount, Edit, and ThemeSwitch no longer stall synchronously for 37+ slices, deduplicated and coalesced token/minimap theme rebuilds, cached decoration rects/pens and inline content `TextLayout`s, and added viewport culling in `DiffEditorDeletedLinesView`.
  - `ChatThread`: tightened `ChatThreadMarkdownSniffer` so mid-sentence `#` no longer instantiates full Markdown subtrees for plain messages, eliminated double text-shaping passes in `ChatThreadBubbleBody`, added a `Markdown` recycle pool, and version-gated realized row refreshes (2.6× lower append allocations).
  - `MonarchCodeHighlighter`: replaced O(L²) streaming line-span array reallocations with 32-line sealed chunked immutable snapshots and O(1)/O(log L) prefix matching.
- **GradientMesh, Special, Blocks, Illustrations, and Mobile (`TKCode.Arc.GradientMesh`, `TKCode.Arc.Special`, `TKCode.Arc.Special.Ai`, `TKCode.Arc.Blocks.*`, `TKCode.Arc.Mobile`)**:
  - `GradientMesh`: switched upscaling to bilinear (`LowQuality`), replaced per-frame `PushOpacity` grain with quantized immutable brushes, removed the uncached 18 px volatile backdrop blur over the smooth mesh, and paced idle drift to 30 fps (render time 484 ms → 0.08 ms).
  - `ServerRack`: eliminated ~65–70 per-frame `PushOpacity` save-layers with 16-step quantized brush/pen/image-brush tables, cached static chassis and faceplate layers into 96-DPI `RenderTargetBitmap`s, and paced passive desktop idle telemetry to 24 fps (render time 377 ms / 2.37 MB → 0.08 ms / 2.8 KB).
  - `PrizeWheel`, `GestureOnboarding`, `CursorTrailDraw`, `VoiceOrb`, `HoloCard`, `GlassPane`, `AgentStatusFace`, and `ModelTrainingChart`: pre-baked static wheels, shadows, and SDF dot-grid tiles into cached bitmaps, eliminated per-frame `PushOpacity` save-layers and brush/pen allocations, converted `VoiceOrbTexture` to `float` + `MathF.SinCos`, capped `HoloCardSheen` bake resolution with bulk pixel copies, and paced idle loops (cutting render times from 30–121 ms to 0.3–1.9 ms).
  - `AuroraHero`, `HeroSection`, `OfficesMap`, `RevenueGlobe`, `TaskBreakdown`, `CommandPalette`, `ProductListing`, and `Illustrations` (`DataFlow`, `VectorSearch`, `PaymentFlow`): replaced nested `PushOpacity`/`OpacityMask` save-layers, heavy 48–55 px blurred `BoxShadow`s on transformed panels, `HeroGrain` tile surfaces, and 1,500–2,600-call dot loops with cached SDF/render-target bitmaps, tiled brushes, and soft shadow layers; replaced breakpoint visual-tree destruction in `HeroDashboard` and `TaskBreakdown` with in-place layout updates (cutting `TaskBreakdown` resize allocations from 7.75 MB to 281 KB); capped animated brush/pen caches in `AnalyticsPalette` and `RevenueGlobeCanvas`; reconciled `ProductListing` cards in place.
  - `Mobile` (`WheelPicker`, `CarouselPager`): restricted `WheelPicker` per-frame layout updates to the visible window and added lazy on-demand page materialization in `CarouselPager`.

## 1.3.4-preview.2 - 2026-12-09

A patch preview fixing Markdown text reflow and `SplashScreen` reopening, further optimizing `ServerRack` steady-state rendering, and updating the project templates for modular block packages and current dependencies. No existing public API changes. Install it with `--version 1.3.4-preview.2` (or `--prerelease`).

### Changed

- `TKCode.Arc.Templates`: updated `Microsoft.Extensions.DependencyInjection` to 11.0.0 for `net10.0`+ and cross-platform templates (keeping 10.0.15 on `net8.0`), updated `xunit.runner.visualstudio` to 4.0.2, replaced umbrella `TKCode.Arc.Blocks` references with domain-specific `TKCode.Arc.Blocks.{App,Ai,Analytics,Screens}` packages plus selective registration, enabled Monarch highlighting for streamed Markdown code blocks in `tkcode-arc-ai-chat`, added `net11.0-browser` support to `tkcode-arc-xplat`, aligned the library sample/test project settings, and guarded settings-store directory creation.

### Fixed

- `StreamMark` (`TKCode.Arc.StreamMark`): repeated width reflow no longer disposes shaped text runs owned by Avalonia's `TextRunCache`, preventing use-after-dispose crashes in table and text segment layout.
- `SplashScreen` (`TKCode.Arc`): opening a splash screen whose initial template was applied while closed now restores control opacity correctly, including after closing and reopening it.

### Performance

- `ServerRack` (`TKCode.Arc.Special`): replaced the full-stage `OpacityMask` save-layer with lightweight edge overlays, pre-baked reusable procedural textures and render caches, skipped settled spring integration, cached uptime/network/percent strings and layout state, and reduced steady-state simulation hot-path allocations to effectively zero.

## 1.3.4-preview.1 - 2026-12-09

A patch preview adding the interactive `ServerRack` component in `TKCode.Arc.Special` alongside `FolderStack` spring, bitmap-cache, and incremental-update performance improvements. No existing public API changes. Install it with `--version 1.3.4-preview.1` (or `--prerelease`).

### Added

- **Special components (`TKCode.Arc.Special`)**:
  - `ServerRack` (`Data`): interactive infrastructure status rack of brushed-aluminum 1U and 2U devices (`ServerRackUnit`, `ServerRackUnitKind.Server`/`Switch`/`Storage`, `ServerRackUnitStatus`) with procedural metal and powder-coat textures, pointer-tracked and idle-drifting specular sheen, Poisson-blink activity LEDs, 2U spinning fans behind perforated hex grilles, 24-port switch LEDs, 12-bay storage drive LEDs, recessed LCD readouts, 240 Hz hard-stop spring drawers with rubber-band drag physics, telescopic 3-layer ball-bearing rails with latch flash, backing-out knurled thumbscrews, whole-rack sway/bump impact feedback, recessed dark-glass lid displays with 3 live Catmull-Rom scrolling sparklines (CPU, memory, network), full simulated power-cycle sequence (shutdown, off, staggered lamp test, boot, health-LED bloom, faceplate light sweep, rack green wave, and header status chip pop/shake), complete keyboard navigation and live-region announcements (`UseServerRack()`).

### Performance

- `FolderStack` (`TKCode.Arc.Special`): pre-baked physical spring constants computed once at static initialization (no per-retarget or per-frame `Math.Sqrt` and divisions in closed-form evaluation), zero-allocation geometry/projection and motion-tick hot paths (pinned by tests), bitmap-cached card shadows and flap surface without extra border wrappers, incremental item property patching without rebuilding or waking motion, volatile scrim lifecycle tied strictly to background card tucking, and shared theme-cached card rim pens and surface colors across pooled cards.

## 1.3.3 - 2026-12-07

Stable release of 1.3.3, consolidating `1.3.3-preview.1` through `1.3.3-preview.13` along with the new `FolderStack` component and a library-wide allocation, memory and visual-tree lifetime pass across every package. No existing public API changes since `1.3.3-preview.13`.

### Highlights

- **Modular package splits**: 10 new focused packages — `TKCode.Arc.Monarch`, `TKCode.Arc.DataGrid`, `TKCode.Arc.RichTextEditor`, `TKCode.Arc.Special.Ai`, `TKCode.Arc.Blocks.Core`, `TKCode.Arc.Blocks.App`, `TKCode.Arc.Blocks.Ai`, `TKCode.Arc.Blocks.Analytics`, `TKCode.Arc.Blocks.Screens` and `TKCode.Arc.Blocks.Marketing` — plus the standalone `TKCode.Arc.GradientMesh` package, so apps reference (and ship) only what they use.
- **Trim-safe on-demand & auto-registration**: source-generated per-component (`Use<Component>()`) and per-category (`Use<Category>()`) registration with cross-package dependency resolution, and consumer-side `<ArcAutoRegister>true</ArcAutoRegister>` / `UseArcAuto()` scanning — measured −90.6% Arc DLLs (trimmed) and −76.6% executable size (NativeAOT) on a typical app.
- **New components**: 17 uiarc.dev components (`WaveText`, `LensRange`, `ChordDiagram`, `Beeswarm`, `PadlockToggle`, `DotMatrixLoader`, `GooeyMenu`, `SpoilerDust`, `GestureOnboarding`, `InfiniteMoodboard`, `OfficesMap`, `ManifestoScroll`, `ZoomIntoUi`, `AuroraHero`, `LogoField`, `FooterMarquee`, `GradientMesh`), `FolderStack`, `SearchBox`, `SplashScreen`, `FullScreenPanel` + window fullscreen, `ArcSmoothScroll`, and Calendar day decorations with built-in Chinese lunar & 24 solar terms.
- **Monarch highlighting everywhere**: code highlighting moved onto Arc's own Monarch tokenizers (no TextMate): 7.7× faster streamed highlighting on average, about a tenth of the allocations, a 6× faster first block and no native libraries.
- **Code editor**: cursor, selection, undo/redo and find API, and LSP semantic highlighting out of the box.
- **Graphics3D**: beveled PBR card geometry, procedural studio softbox environment, HiDPI render scaling, and zero-copy GPU readback presentation on WebAssembly.
- **C# 15 / .NET 11**: compact token descriptor emission, native Zstandard on `net11.0`, and opt-in Runtime Async (`<ArcRuntimeAsync>true</ArcRuntimeAsync>`; off by default so `net11.0` libraries keep running on Mono-based WebAssembly).
- **Memory & allocations**: a library-wide pass — fire-and-forget motion without completion-task allocations, shared theme resource dictionaries, zero-cost smooth scrolling when disabled, lazy spinner loops, cached Lucide geometries, streaming image loads, and immutable pens and pooled visuals across render-heavy controls (details below).

### Added

- **Special components (`TKCode.Arc.Special`)**:
  - `FolderStack` (`Galleries`): interactive photo folder with OKLab accent-tinted back plate and tab, 3D-hinged frosted glass front flap (`perspective(520) rotateX(-34°)` with native compositor backdrop blur and `ReduceTransparency` solid fallback), staggered arc card fan with hover/focus lift and neighbor nudge, fly-out centered preview with blurred scrim and caption, pooled card visuals, single-loop zero-allocation spring physics, and complete keyboard/accessibility support (`UseFolderStack()`).

### Performance

- **Motion (`TKCode.Arc.Core`)**: `MotionValue<T>` fire-and-forget animations no longer allocate a completion `Task` (new internal `Start` used across the controls), `ArcSpringEasing` instances for `(duration, bounce)` pairs are shared through a bounded thread-safe cache instead of allocated per transition, and stateless built-in easings are shared across theme parses.
- **Smooth scrolling (`ArcSmoothScroll`)**: the wheel hook now attaches lazily on the first tunneled wheel event, so disabled or never-scrolled `ScrollViewer`s pay zero hook, router and handler allocations; spring specs are cached per presenter.
- **Primitives**: `ArcSpinner` defers its animation loop and resource subscriptions until it is actually attached and visible (every `Button` template carries a hidden spinner that now stays idle), and `RollingDigits` releases its resources on visual-tree detach.
- **Themes & scopes (`TKCode.Arc.Foundation`)**: `ArcThemeScope` instances that follow the application state share the manager's active resources (zero extra memory) or one cached `ResourceDictionary` per (isDark, density) pair instead of cloning the full token set per scope, and stale non-active scope dictionaries are dropped when the state changes.
- **Localization (`TKCode.Arc.Foundation`)**: catalog resolution builds the fallback table chain once per language instead of walking it per entry, returning already-complete tables with zero allocation.
- **Images (`ArcImage` / `ArcImageLoader`)**: `avares` and file streams are opened directly instead of copied into memory, and decoders downscale while decoding (`DecodeToWidth` / `DecodeToHeight`) so a large photo for a small card never holds its full pixel buffer.
- **Icons (`TKCode.Arc.Icons.Lucide`)**: parsed icon geometries are cached per `LucideIconKind` instead of re-parsing the path data on every use.
- **Rendering**: render-heavy controls and layers across `TKCode.Arc` (tables, charts, pickers, selects, sliders, text effects), `TKCode.Arc.DataGrid`, `TKCode.Arc.Editor.Controls`, `TKCode.Arc.RichTextEditor`, `TKCode.Arc.AdvancedCharts`, `TKCode.Arc.Special`, `TKCode.Arc.Blocks.*`, `TKCode.Arc.StreamMark`, `TKCode.Arc.Terminal`, `TKCode.Arc.Video` and `TKCode.Arc.Workflow` cache `ImmutablePen`s, geometries and brushes, release transient caches on visual-tree detach, and avoid per-frame allocations (`stackalloc` text paths, pooled visuals).
- **Monarch (`TKCode.Arc.Monarch`)**: compiled lexers share a thread-safe bounded cache so editors can reuse them without unbounded growth.

## 1.3.3-preview.13 - 2026-12-07

A hotfix preview that makes .NET 11 Runtime Async (`runtime-async=on`) opt-in (`<ArcRuntimeAsync>true</ArcRuntimeAsync>`) instead of default-on for `net11.0` builds, fixing runtime crashes when `net11.0` library assemblies run on Mono-based targets such as WebAssembly (`net11.0-browser`). Install it with `--version 1.3.3-preview.13` (or `--prerelease`).

### Fixed

- **Build (`net11.0` / WebAssembly)**: disabled `runtime-async=on` by default in `build/ProjectDefaults.props` (now opt-in via `<ArcRuntimeAsync>true</ArcRuntimeAsync>`). Mono-based runtimes (`net11.0-browser` WebAssembly) do not support .NET 11 Runtime Async and threw on entry into `async` methods compiled into `net11.0` packages, which also interrupted Avalonia Browser's initial resize pass and left high-DPI canvases stuck at `1.0` render scaling (top-left quarter viewport).

## 1.3.3-preview.12 - 2026-12-07

A patch preview adding 17 new uiarc.dev components, the standalone `TKCode.Arc.GradientMesh` package (`UseArcGradientMesh()`), `SearchBox`, `SplashScreen`, `FullScreenPanel`, `ArcSmoothScroll`, Calendar day decorations (including built-in Chinese lunar & 24 solar terms), `SelectedItemBackground`/`SelectedItemForeground` on `TreeView` and `Tabs` ([#249](https://github.com/AIDotNet/TKCode.Arc/issues/249)), a `ReorderableList` drag-preview shadow/corner fix ([#250](https://github.com/AIDotNet/TKCode.Arc/issues/250)), and hot-path rendering/export optimizations. No existing public API changes. Install it with `--version 1.3.3-preview.12` (or `--prerelease`).

### Added

- **New standalone package `TKCode.Arc.GradientMesh`** (`UseArcGradientMesh()`):
  - `GradientMesh`: live interactive mesh gradient editor and edge-to-edge background renderer with linear-light smoothstep color-point blending, 8 integer-frequency Lissajous drift orbits (seamless 20-second loop), deterministic film grain, draggable & keyboard-accessible color handles (scroll/keys to resize spread, double-click to add), floating frosted-glass inspector (9 curated swatches + HSV/hex picker, grain, drift toggle, smooth randomize morph), CSS export (`radial-gradient` + `@property`/`@keyframes` + SVG noise), and pure-managed RFC 2083 2400×1600 PNG export (`ExportPngBytes`, `SavePngAsync`).
- **Core components (`TKCode.Arc` & `TKCode.Arc.Core`)**:
  - `WaveText` (`TextEffects`): per-grapheme spring travelling wave text effect with `Wave`, `Bounce`, and `Scatter` variants, `Both`/`Hover`/`InView`/`Manual` triggers, `Play()`, and OKLab lift tinting.
  - `LensRange` (`Sliders`): dual-thumb magnifying fisheye tick range slider with Gaussian dock swell, magnetic preset detents, trailing-spring value bubbles that fuse into a single pill when they meet, and full keyboard/automation support.
  - `SearchBox` (`TextFields`): search input with an anchored non-focus-stealing custom popup panel (`PopupContent`, `PopupContentTemplate`, `IsPopupOpen`, `OpenOnFocus`, `OpenOnInput`, `MatchAnchorWidth`, `CloseOnEscape`, `CloseOnOutsidePress`).
  - `SplashScreen` (`Overlays`): launch screen overlay supporting brand content, title, subtitle, live status text, determinate/indeterminate progress, `MinimumDuration`, `AutoCloseAfter`, `DismissWhenAsync`, and motion-aware `SplashTransition` (`None`, `Fade`, `ScaleFade`, `SlideUp`).
  - `FullScreenPanel` (`Layout`) & window fullscreen (`ArcWindow`, `TitleBar`, `WindowCaptionButtons`): container that expands any panel, chart or editor across `Content`, `Window`, or `System` `FullScreenMode` without recreating its visual subtree, plus `ArcWindow.ToggleFullScreen()`, `TitleBar.ShowFullScreenButton` / `ToggleFullScreen()`, and localized `EnterFullScreen` / `ExitFullScreen` caption buttons.
  - `ArcSmoothScroll` (`TKCode.Arc.Core`): unified smooth mouse-wheel scrolling for `ScrollViewer` (`UseArcSmoothScrolling()`, `ArcSmoothScroll.DefaultEnabled`, attached `IsEnabled`, `Duration`, `StepSize`), passing trackpad gestures through to native OS inertia and respecting `ArcMotionLevel`.
  - `Calendar` & `DatePicker`: `DayDecorationProvider`, `RefreshDays()`, `CalendarDayDecoration`, `CalendarDayTone`, and built-in `CalendarDayProviders` (`ChineseLunar` with 24 solar terms, `WorkdaysAndHolidays`, `Compose`).
  - `Tabs` & `TreeView`: `SelectedItemBackground` and `SelectedItemForeground` brush properties for customizing active tab and selected tree-row colors ([#249](https://github.com/AIDotNet/TKCode.Arc/issues/249)).
  - `Popover`: `FocusPolicy` (`MoveIntoSurface` / `KeepAnchor`) and `MatchAnchorWidth`.
  - `Select`, `Combobox`, `MultiSelect`, `MorphSelect`, `Cascader` & `ChipGroup`: `RefreshItems()` and automatic option refresh on `INotifyPropertyChanged` / `ArcLanguage` changes.
- **Advanced charts (`TKCode.Arc.AdvancedCharts`)**:
  - `ChordDiagram`: circular flow diagram with planar bilateral cubic-Bézier ribbons, first-reveal ring draw and ribbon pour, spring dataset/period morphing, group isolation, gliding in-ring two-way tooltips, responsive legend, and keyboard navigation.
  - `Beeswarm`: collision-free circle-packed scatter plot with spring-morphing metric/row transitions, linear/log scales, size encoding, horizontal range brush with resize handles and live summary, reference/median line, and category legend filtering.
- **Special components (`TKCode.Arc.Special`)**:
  - `PadlockToggle` (`Loaders`): skeuomorphic brushed-steel padlock privacy switch with 240 Hz shackle push/snap/swivel physics, body bounce, accent keyhole glow with shockwave/glint, rolling Public/Private label, drag/keyboard control, and read-only rattle.
  - `DotMatrixLoader` (`Loaders`): 6 dot-grid animated patterns (`Wave`, `Spiral`, `Rain`, `Ripple`, `Snake`, `Scan`), pattern-ordered determinate progress fill with frontier highlight, and pixel-art dot check/cross resolution states.
  - `GooeyMenu` (`DocksTabs`): liquid floating action button menu using analytical tangent-continuous metaball bridges that stretch, pinch, and merge back seamlessly across `Up`/`Down`/`Left`/`Right` directions with floating label pills and shortcuts.
  - `SpoilerDust` (`Playful`): shimmering drifting particle dust mask for `Text` and `Media` spoilers with radial shockwave reveal from the tap point, mouse/pen parting, and toggleable re-concealment.
  - `GestureOnboarding` (`Cursor`): 4-slide interactive gesture tutorial carousel (`Swipe`, `PressAndHold`, `DoubleTap`, `PullToRefresh`) with live mini-interfaces, synchronized translucent hand coach overlay, completion summary, and full keyboard alternatives.
  - `InfiniteMoodboard` (`Galleries`): endless toroidal 2D photo canvas with zero-overlap tiled visual pooling, `DragTracker`/`VelocityTracker` momentum throw, velocity parallax/tilt, and live-tracked spring expansion morph to full frame.
- **Marketing blocks (`TKCode.Arc.Blocks.Marketing` & `BlockCatalog`)**:
  - `OfficesMap` (`Content`): dotted Natural Earth Robinson-projection world map shaded by live solar daylight/twilight terminator, pulsing open-office beacons, live local clocks, curved connecting arcs, and a gliding city detail card.
  - `ManifestoScroll` (`Content`): large display-type scroll manifesto with word-by-word reading-head illumination, `*emphasis*`/`Highlight`/`EmphasisWords` accents, staggered sentence lock press, sticky scroll tracking, and progressive arc-length calligraphic signature drawing.
  - `ZoomIntoUi` (`Features`): scroll-driven logarithmic zoom camera with inverse-scale non-drifting focus flying from a crisp vector product dashboard (or custom content) down to a single data point with synchronized captions and callouts.
  - `AuroraHero` (`Heroes`): full-screen hero with rising multi-curtain aurora light ribbons, phase-locked specular glass rim light on a frosted product window, word-by-word headline reveal, and live two-stage automated issue triage routing.
  - `LogoField` (`SocialProof`): brand-colored customer logo wall that magnetically parts around the pointer on damped springs, snaps back smoothly, and opens an inline/overlay case study card with roving keyboard grid navigation.
  - `FooterMarquee` (`HeadersFooters`): editorial footer with an oversized continuous wordmark marquee that couples to scroll velocity, leans dynamically via spring skew, scrubs/throws under drag with inertia, and slows smoothly on hover.

### Performance

- `GradientMesh` (`TKCode.Arc.GradientMesh`): hoisted per-row lobe culling, SIMD `Vector<float>` smoothstep pixel rasterization (4.1× faster at 256×170), parallel banded PNG encoding with `ArrayPool<byte>` (2.1× faster and −43% allocations at 2400×1600), and background `SavePngAsync` so PNG export never blocks the UI thread.
- `OfficesMap` & `InfiniteMoodboard`: batched ~1,600 landmass dots and canvas grid dots into cached `StreamGeometry` paths instead of per-dot draw calls.
- `DotMatrixLoader`, `ManifestoScroll`, `ChordDiagram`, `Beeswarm`, `GestureOnboarding` & `AuroraHero`: eliminated per-item and full-frame `PushOpacity` save-layers, cached static track geometry and tiled grain brushes, pre-sorted `BeeswarmLayout` row order, and replaced mutable `Pen` allocations with `ImmutablePen`.
- `PadlockToggle`: shared deterministic brushed-steel grain pixels across instances, disposed `WriteableBitmap` on visual-tree detach, skipped 240 Hz sub-stepping when idle, and cached token metrics.
- `SpoilerDust`, `GooeyMenu`, `LogoField` & `LensRange`: reused mutable `RadialGradientBrush` masks with LUT sine/Taylor curl, cached token/brand resources, and short-circuited far (>5σ) fisheye ticks.

### Fixed

- `ReorderableList` (`TKCode.Arc`): excluded the lifted row's box shadow from the drag preview `VisualBrush` and clipped preview corners to the item's rounded geometry ([#250](https://github.com/AIDotNet/TKCode.Arc/issues/250)).

## 1.3.3-preview.11 - 2026-12-06

A feature preview introducing modular package splits (10 new focused packages), source-generated trim-safe on-demand & auto-registration (`<ArcAutoRegister>true</ArcAutoRegister>` / `UseArcAuto()`), C# 15 / .NET 11 size and performance optimizations, and zero-readback browser Skia GL presentation in Graphics3D. Install it with `--version 1.3.3-preview.11` (or `--prerelease`).

### Added

- **Source-generated on-demand registration (`TKCode.Arc.Foundation` & `TKCode.Arc.Foundation.Generators`)**:
  - `[ArcComponentRegistry]` generates trim-safe, reflection-free per-component (`Use<Component>()`) and per-category (`Use<Category>()`) methods plus automatic same-assembly **and cross-package** semantic XAML/C# dependency resolution without referencing `ArcGeneratedAssets`, enabling ILLink and NativeAOT to strip unused controls, design tokens, localization catalogs and compiled XAML themes.
  - `ArcBuilder.ConfigurePackage` merges repeated and cross-package selective registrations additively (deduplicating tokens, themes and language catalogs per package).
  - Enabled on `TKCode.Arc` (`UseArcControls(c => ...)`), `TKCode.Arc.AdvancedCharts` (`UseArcAdvancedCharts(c => ...)`), `TKCode.Arc.DataGrid` (`UseArcDataGrid(c => ...)`), `TKCode.Arc.RichTextEditor` (`UseArcRichTextEditor(c => ...)`), `TKCode.Arc.Mobile` (`UseArcMobile(c => ...)`), `TKCode.Arc.Special` (`UseArcSpecial(c => ...)`), `TKCode.Arc.Special.Ai` (`UseArcSpecialAi(c => ...)`) and all five `TKCode.Arc.Blocks.*` domain packages.
  - Consumer-side auto-registration: set `<ArcAutoRegister>true</ArcAutoRegister>` (and optional `<ArcComponent Include="..." />` for dynamically constructed controls) to scan the app's `.axaml` and `.cs` sources against assembly-level `[ArcComponentMap]` metadata and generate `arc.UseArcAuto()`. Measured on `osx-arm64` (`net10.0`, `Release`): a minimal `Button + Badge + Switch` app drops from `3,696.5 KB` → `348.5 KB` Arc DLLs (−90.6%, `TKCode.Arc.dll` `3,335.5 KB` → `110.0 KB`) under `PublishTrimmed=true` and `24.47 MiB` → `9.61 MiB` executable (−60.7%) under `PublishAot=true`; a `Sidebar + Input + Button + Badge` app drops from `13.46 MiB` → `773.0 KB` Arc DLLs (−94.4%) under `PublishTrimmed=true` and `56.91 MiB` → `13.31 MiB` executable (−76.6%, −43.60 MiB) under `PublishAot=true`.
- **New split packages** (keeping existing `TKCode.Arc` namespaces and token identities):
  - `TKCode.Arc.Monarch`: standalone pure-.NET Monarch tokenizer and 90 built-in language definitions extracted from `TKCode.Arc.Editor`. `TKCode.Arc.Highlighting` now depends on `TKCode.Arc.Monarch` (~953 KB) instead of `TKCode.Arc.Editor` (~3.21 MB).
  - `TKCode.Arc.DataGrid`: standalone spreadsheet `DataGrid` package (`UseArcDataGrid()`), extracted from `TKCode.Arc.AdvancedCharts`.
  - `TKCode.Arc.RichTextEditor`: standalone block-based `RichTextEditor` package (`UseArcRichTextEditor()`), extracted from `TKCode.Arc`.
  - `TKCode.Arc.Special.Ai`: standalone package for the 52 AI special components (`UseArcSpecialAi()`), extracted from `TKCode.Arc.Special`.
  - `TKCode.Arc.Blocks.Core`, `TKCode.Arc.Blocks.App` (`UseArcBlocksApp()`), `TKCode.Arc.Blocks.Ai` (`UseArcBlocksAi()`), `TKCode.Arc.Blocks.Analytics` (`UseArcBlocksAnalytics()`), `TKCode.Arc.Blocks.Screens` (`UseArcBlocksScreens()`), `TKCode.Arc.Blocks.Marketing` (`UseArcBlocksMarketing()`): domain-scoped block packages. `TKCode.Arc.Blocks` remains an umbrella package referencing all five so existing `UseArcBlocks()` callers keep working unchanged.

### Performance & Size (C# 15 / .NET 11)

- **Runtime Async on `net11.0`**: enabled `runtime-async=on` for `net11.0` builds across all library packages (opt-out via `<ArcRuntimeAsync>false</ArcRuntimeAsync>`), eliminating compiler-generated async state-machine structs and reducing `net11.0` Release assemblies by up to 5.1% (e.g., `TKCode.Arc.Editor.Controls` −5.1%, `TKCode.Arc.Editor` −3.8%, `TKCode.Arc.Editor.Lsp` −3.0%).
- **Compact token descriptor emission (`TKCode.Arc.Foundation` & `TKCode.Arc.Foundation.Generators`)**: `TokenEmitter` now builds descriptors through `ArcTokenDescriptor.Create(...)` and shared `Parse*` helpers instead of emitting one `*TokenDescriptor` subclass per control token (~450 generated classes eliminated, saving ~195 KB across `net8.0`/`net10.0`/`net11.0`).
- **Native Zstandard in `TKCode.Arc.Graphics3D` (`net11.0`)**: KTX2 supercompression decoding uses `System.IO.Compression.ZstandardDecoder` on `.NET 11+` and excludes the pure-C# fallback decoder from `net11.0` builds (saving ~21 KB and improving decode throughput).
- **C# 15 language adoption**: marked closed AST hierarchies (`BlockNode`, `ContainerNode` in `StreamMark`; `ShaderNode` in `Graphics3D`) as `closed class` for exhaustive pattern matching, and adopted collection expression capacity arguments (`[with(capacity: ...), ...]`) in `MonarchCodeHighlighter`.
- **`TKCode.Arc.Graphics3D.Browser`**: added zero-readback `BrowserSkiaGlPresenter` and touched GL sampler tracking for faster WebAssembly 3D rendering.

### Changed / Migration

- Apps using `DataGrid`: add a package reference to `TKCode.Arc.DataGrid` and call `.UseArcDataGrid()` inside `UseArc(...)`.
- Apps using `RichTextEditor`: add a package reference to `TKCode.Arc.RichTextEditor` and call `.UseArcRichTextEditor()` inside `UseArc(...)`.
- Apps using AI components from `TKCode.Arc.Special` (`ToolCall`, `ReasoningBlock`, `AgentPlan`, `ImageReveal`, etc.): add a package reference to `TKCode.Arc.Special.Ai` and call `.UseArcSpecialAi()` inside `UseArc(...)`.
- Apps using `TKCode.Arc.Blocks` may keep referencing the umbrella `TKCode.Arc.Blocks` package, or switch to individual `TKCode.Arc.Blocks.*` domain packages for up to 70–85% smaller managed footprint.

## 1.3.3-preview.10 - 2026-12-04

A patch preview optimizing WebAssembly and bitmap-presented `Viewport3D` performance (zero-copy GPU Y-flip readback, compact cubemap IBL prefiltering, and LUT-accelerated `StudioEnvironment`). Install it with `--version 1.3.3-preview.10` (or `--prerelease`).

### Changed

- `TKCode.Arc.Graphics3D.Controls`: single-threaded / browser `BitmapPresenter` now reads OpenGL/WebGL framebuffers directly into the locked `WriteableBitmap` via `OffscreenFramebuffer.ReadInto` and flips vertically on the GPU in `Draw()`, eliminating the intermediate pixel buffer allocation and per-row CPU copy loop.
- `TKCode.Arc.Graphics3D`: `Renderer` no longer upscales compact procedural `CubeTexture` environments (e.g. `32×32` or `64×64`) to `512×512` before IBL prefiltering, and uses `64×64` / 32-sample GGX prefiltering on Browser WebAssembly for faster first paint.
- `TKCode.Arc.Graphics3D`: `StudioEnvironment.Create` now uses a precomputed sRGB lookup table and multiplication powers instead of per-pixel `MathF.Pow`, tuned to dark studio metallic reflections.

## 1.3.3-preview.9 - 2026-12-04

A patch preview adding beveled PBR card geometry, a procedural studio softbox environment cubemap, and HiDPI render scaling controls to `TKCode.Arc.Graphics3D` / `Viewport3D`. Install it with `--version 1.3.3-preview.9` (or `--prerelease`).

### Added

- `TKCode.Arc.Graphics3D`: `RoundedCardGeometry` builds a chamfered rounded-rectangle card slab with three material groups (front `+Z`, horizontally mirrored back `-Z` for 180° flips, and smooth-normal metallic rim) plus tangent frames for anisotropic brushed-metal shading.
- `TKCode.Arc.Graphics3D`: `StudioEnvironment.CreateSoftbox(...)` generates a procedural 6-face sRGB `CubeTexture` studio softbox rig for metallic PBR IBL across OpenGL, OpenGL ES, and WebGL 2.
- `Viewport3D` (`TKCode.Arc.Graphics3D.Controls`): `MaxRenderScale` (`double`, default `0`, unlimited) caps the internal render scale factor to keep bitmap/WebGL readbacks responsive on high-DPI displays.

### Changed

- `TKCode.Arc.Graphics3D.Controls`: `BitmapPresenter` now flips rendered rows via pinned `Buffer.MemoryCopy` instead of per-row `Marshal.Copy` allocations.

## 1.3.3-preview.8 - 2026-12-03

A patch preview improving LSP semantic highlighting in `CodeEditor` so connected language servers color classes, interfaces, methods, readonly variables and deprecated symbols out of the box. Install it with `--version 1.3.3-preview.8` (or `--prerelease`).

### Added

- `CodeEditor` (`TKCode.Arc.Editor.Controls`): `SemanticHighlighting` (`bool`, default `true`), mirroring Monaco's `semanticHighlighting.enabled` option to toggle semantic token highlighting from connected language servers or registered semantic token providers.

### Fixed

- `TKCode.Arc.Editor`: `StandaloneSemanticTokensTheme` now matches only explicitly defined rules in `TokenTheme` (returning `NoStyling` for unmatched token types and intermediate trie nodes so syntax highlighting is never overwritten with the default foreground), resolves semantic token modifiers regardless of legend order (including wildcard rules such as `*.deprecated`), and falls back along standard LSP and language-server super-types (`class`/`struct`/`interface`/`enum`/`recordClass` → `type`, `method`/`extensionMethod` → `function`, `field` → `property` → `variable`, etc.).
- `CodeEditor` (`TKCode.Arc.Editor.Controls`): the built-in `arc` light and dark token themes now enable semantic highlighting and include VS Code Light+/Dark+ rules for standard LSP semantic token types and modifiers (`namespace`, `type`, `class`, `struct`, `interface`, `enum`, `typeParameter`, `function`, `method`, `macro`, `variable`, `variable.readonly`, `variable.defaultLibrary`, `parameter`, `property`, `property.readonly`, `enumMember`, `event`, `decorator`, `modifier`, `controlKeyword`, `*.deprecated`), and delayed idle timers safely marshal to the UI thread when triggered from background callbacks.

## 1.3.3-preview.7 - 2026-12-03

A dependency update preview: Avalonia 12.2.1, Mermaider 0.19.0 and the Svg 5.2.4 managed packages, with no Arc API changes. Install it with `--version 1.3.3-preview.7` (or `--prerelease`).

### Changed

- Avalonia 12.2.0 → 12.2.1. Every package now asks for Avalonia `[12.2.1, 13.0.0)` (was `[12.2.0, 13.0.0)`), so an app that pins Avalonia 12.2.0 moves to 12.2.1 or later with this release.
- `TKCode.Arc.StreamMark.Mermaid`: Mermaider 0.18.0 → 0.19.0 (and Sugiyama 0.19.0 with it); `Svg.Model`, `Svg.Custom`, `ShimSkiaSharp` and `Svg.SceneGraph` 5.2.3 → 5.2.4. `Svg.Skia` and `Svg.Animation` stay on 5.1.1, because 5.2 needs SkiaSharp 4, which Avalonia 12 does not ship.
- Unchanged on purpose: Roslyn stays at 5.9 (newer generators would not load in the .NET 10 SDK's compiler), xunit stays on 3.x (Avalonia.Headless.XUnit 12.2.1 is still built on xunit.v3 3.2.2), and TextMateSharp, Shouldly, BenchmarkDotNet and the public API analyzers are already on their latest stable releases.

## 1.3.3-preview.6 - 2026-12-03

A preview that moves code highlighting onto Arc's own Monarch tokenizers (no TextMate any more: 7.7× faster streamed highlighting on average, about a tenth of the allocations, a 6× faster first block and no native libraries), with new grammars for every language TextMate covered, and speeds up large documents in `CodeEditor`. It removes `ArcHighlighting.SharedHighlighter` and `ArcHighlightLanguages` (see Removed). Install it with `--version 1.3.3-preview.6` (or `--prerelease`).

### Changed

- `TKCode.Arc.Highlighting`: `UseArcHighlighting()` now tokenizes code with the Monarch tokenizers of `TKCode.Arc.Editor` (the ones `CodeEditor` uses, pure .NET) instead of TextMate, for `CodeBlock`, the rich text editor's code blocks, Markdown fenced code (`MarkdownHighlightPlugin`) and the blocks that use the same highlighter (`CodeReview`, `CodeMagicMove`, `CodeSuggestion`, `DesignToCode`, `InstallSnippet`, AI answers). The package no longer depends on TextMate (see Removed). The roles and colors are the same nine roles in Arc's palette. Measured on ten languages (`tools/highlighting/Benchmarks`): a streamed 120-line block highlights 7.7× faster (geometric mean; from 1.9× for XML to 24× for JavaScript) with about a tenth of the allocations (32.1 MB → 2.8 MB for the ten), and the first block of each of ten languages in a fresh process is ready after 61 ms instead of 362 ms, with 4.5 MB of managed heap instead of 35 MB (no TextMate registry, grammar JSON or native Oniguruma to load).
  - Every language name the TextMate engine knew still highlights (checked by the benchmark's `coverage` mode against TextMateSharp's grammars and StreamMark's aliases). The languages Monaco has no grammar for get one in this package: JSON (keys as properties), JSX and TSX (tags, components as types, attributes as properties, `{...}` expressions), Makefile, TOML, LaTeX, BibTeX, AsciiDoc, Typst, Groovy (and Gradle, Jenkinsfile), HLSL, Unity ShaderLab (with its HLSL program highlighted as HLSL), x86 assembly (NASM, MASM, GAS), log files and `.gitignore`-style ignore files.
  - Monaco's grammars are patched where they colored worse than TextMate's (`MonarchGrammarPatches`, the copies stay in this package): C# type names (declarations, generics, `new`, `is`, `typeof`), Python decorators, f-strings and `#` comments, shell nested quotes inside `$(...)`, YAML block scalars with deeper `#` lines, and TypeScript's primitive types; a generic call (`useState<number>(...)`) takes the function role.
  - Remaining differences from TextMate: identifiers followed by `(` take the function role in every language, CSS in HTML `<style>` takes CSS's roles, TOML keys are properties (TextMate read TOML with its INI grammar) and assembly registers are types.
- `CodeEditor` (`TKCode.Arc.Editor.Controls`): large documents edit faster. Above 16 K characters the `Text` property is no longer rebuilt on every keystroke but coalesced (it is still exact whenever it is read, and `TextChanged` still fires per edit); word wrap waits for the first layout instead of wrapping the whole document at one column; the line-break computer is shared between editors.
- `TKCode.Arc.Editor`: bracket pair colorization reads the model line by line instead of copying the whole text; background tokenization runs in short idle slices and keeps its state between lines; search uses the faster expression for every text without surrogate pairs (not only ASCII text) and compiles regular expressions.

### Removed

- **Breaking, outside the deprecation rule (owner's decision):** `TKCode.Arc.Highlighting` no longer references TextMate. `ArcHighlighting` and its `SharedHighlighter` property (the shared Light+ TextMate engine, shipped since 1.3.2-preview.4 and in 1.3.2) are removed in this minor version instead of going through `[Obsolete]` until 2.0, because the property's type is TextMate's and keeping it would keep TextMateSharp, its 6.7 MB of grammars and the native Oniguruma library in the dependencies of every app that highlights code. Migration: nothing to do for `CodeBlock`, the rich text editor and Markdown (`UseArcHighlighting()` covers them); code that used `SharedHighlighter` references `TKCode.Arc.StreamMark.TextMate` itself and creates its own `TextMateSyntaxHighlighter` (for Markdown, add StreamMark's `TextMatePlugin` to `MarkdownServices.Plugins`).
- The `ArcHighlightLanguages` MSBuild property and the package's `build` / `buildTransitive` targets are removed: there are no TextMate grammars left to trim. A project that still sets the property builds as before; the setting has no effect.

## 1.3.3-preview.5 - 2026-12-02

A patch preview adding unit-label visibility and formatting options to `Countdown` and removing the empty top placeholder on collapsed `Sidebar` sections. Install it with `--version 1.3.3-preview.5` (or `--prerelease`).

### Added

- `Countdown` (`TKCode.Arc`): `AreUnitLabelsVisible` (`bool`, default `true`) hides the unit names below the digits (or the `d`/`h`/`m`/`s` suffixes in `Compact`, separating groups with colons instead) and reclaims their height and column padding; `UnitLabelFormatter` (`Func<CountdownUnits, string?>?`, default `null`) allows customizing or localizing each unit label ([#242](https://github.com/AIDotNet/TKCode.Arc/issues/242)).

### Fixed

- `Sidebar` (`TKCode.Arc.Blocks`): when collapsed to the icon rail, the first visible section's heading (which has neither a visible title nor a separator line above it) is now hidden instead of leaving a blank vertical gap above the first icon, and empty titled sections are omitted on the rail ([#243](https://github.com/AIDotNet/TKCode.Arc/issues/243)).

## 1.3.3-preview.4 - 2026-12-02

A patch preview addressing five reported issues (`ThemeSwitcher` HiDPI transition ghosting, `NumberField` compact height, `SignaturePad` clipping and bounds, `Dock` auto-hide toggle button, and cross-package corner/pixel preset tolerance), with no public API changes. Install it with `--version 1.3.3-preview.4` (or `--prerelease`).

### Changed

- `DockGroupView` (`TKCode.Arc.Dock`): docked tool groups now show a direct auto-hide toggle button (`PART_AutoHide`) beside the overflow and menu buttons whenever the active tool pane can auto-hide and the layout is not locked, pairing with the flyout's pin button for one-click toggle in both directions ([#240](https://github.com/AIDotNet/TKCode.Arc/issues/240)).

### Fixed

- `ThemeSwitcher` (`TKCode.Arc`): on displays scaled above 100%, the page-transition snapshot is now captured into a 96-DPI bitmap at physical pixel size via `VisualBrush` scaling instead of a scaled-DPI `RenderTargetBitmap`, avoiding `Avalonia.Skia`'s `_postTransform` double-scaling after `BoxShadow`/clip `RestoreCanvas()` that shifted and enlarged child text during the transition ([#232](https://github.com/AIDotNet/TKCode.Arc/issues/232)).
- `NumberField` (`TKCode.Arc`): implemented `NumberFieldToken.ApplyCompact` so `Small` / `Medium` / `Large` heights match compact `ControlSize` (`28` / `34` / `40`) alongside `Input` and `Select` ([#238](https://github.com/AIDotNet/TKCode.Arc/issues/238)).
- `SignaturePad` (`TKCode.Arc`): clipped ink strokes and the clear wipe to the pad's inner rounded border, ignored presses outside the rounded corners, and bounded/split drags that leave the pad at the boundary so off-canvas motion is neither drawn nor exported ([#239](https://github.com/AIDotNet/TKCode.Arc/issues/239)).
- `TKCode.Arc.Foundation` / `TKCode.Arc.Themes.Corners` / `TKCode.Arc.Themes.Pixel`: built-in cross-package presets (`ArcCornerPresets`, `ArcPixelPresets`) now skip unknown token names on registered controls so pairing a newer theme package with an older control package no longer fails theme startup with `ArcThemeException`, while invalid values for known tokens and user presets remain strictly validated ([#241](https://github.com/AIDotNet/TKCode.Arc/issues/241)).

## 1.3.3-preview.3 - 2026-12-01

A preview adding the `CodeEditor` cursor, selection, undo/redo and find API, a `Ghost` variant for the select controls, rectangle caption buttons, public `SegmentedItem`, selected-item colors for `ToggleGroup` / `SegmentedControl`, and thumbnail-sized Markdown images (`MarkdownServices.ImageMaxSize`), with fixes for the select trigger states and the code editor's hover card shadow. Install it with `--version 1.3.3-preview.3` (or `--prerelease`).

### Added

- `CodeEditor` (`TKCode.Arc.Editor.Controls`): the cursor and selection API a host needs to drive the editor from code (#228), named after Monaco's `ICodeEditor`, with positions and selections as the public `TextPosition` / `TextSelection` / `TextRange` (1-based line and column in UTF-16 code units):
  - `GetPosition()`, `GetSelection()`, `GetSelections()`, `SetPosition(...)`, `SetSelection(...)`, `SetSelections(...)`;
  - `RevealLine`, `RevealPosition` and `RevealRange`, each also as `...InCenter` and `...InCenterIfOutsideViewport` (`RevealRangeAtTop` for ranges);
  - the `CursorPositionChanged` and `CursorSelectionChanged` events, with `CodeEditorCursorPositionChangedEventArgs` / `CodeEditorCursorSelectionChangedEventArgs` (new position or selection, the old selections, `Source` such as `keyboard`, `mouse` or `api`, and a `CodeEditorCursorChangeReason`).
- `CodeEditor` (`TKCode.Arc.Editor.Controls`): undo and redo from code (#233): `CanUndo` and `CanRedo` (read-only Avalonia properties, as on `RichTextEditor`), `Undo()` and `Redo()` (they return whether a step ran), `PushUndoStop()` to end the current undo step, and the `UndoRedoStateChanged` event.
- `CodeEditor` (`TKCode.Arc.Editor.Controls`): `ShowFind()`, `ShowFindReplace()` and `CloseFind()` open and close the built-in find and find-and-replace widget from code (#233).
- `ToggleGroup` and `SegmentedControl` (`TKCode.Arc`): `SelectedItemBackground` and `SelectedItemForeground` brush properties set the fill behind the selected option (the gliding fill, or each pressed option's fill in multiple mode; the segmented pill) and its text and icon color, per instance or from a style, for backgrounds where the default selected look is hard to tell from the other options. Null (cleared) keeps the theme's colors (#227).
- `SegmentedItem` (`TKCode.Arc`) is now public (it was internal), so that XAML styles and Rider's checks can address `arc|SegmentedItem` (#231). It has a token of its own, `SegmentedItemToken` (identity `SegmentedControlItem`, because `TKCode.Arc.Mobile` already has a `SegmentedItem` token). `TKCode.Arc.Mobile` also has a `SegmentedItem` in its own namespace; a C# file that imports both namespaces aliases one side.
- `ArcWindow` / `TitleBar` / `WindowCaptionButtons` (`TKCode.Arc`): `CaptionButtonVariant` (`Round` | `Rectangle`, #230) picks the shape of the drawn caption buttons. `Round` is the default and the look is unchanged; `Rectangle` draws Windows-style flat buttons that are as tall as the title bar, 46 wide (`WindowCaptionButtonsToken.RectangleButtonWidth`), touch each other and the window's right edge (`TitleBarToken.RectangleButtonsPadding`), with square corners, and the close button turns solid danger under the pointer. Inherited, so setting it on the `ArcWindow` is enough; it applies only while the bar draws the buttons (`CaptionButtons` `Drawn`, or `Auto` outside macOS). New token entries: `WindowCaptionButtonsTokenKind.RectangleButtonWidth` and `RectangleCloseHoverForeground`, `TitleBarTokenKind.RectangleButtonsPadding`.
- `FieldVariant` (`TKCode.Arc.Core`, `Outline` default | `Ghost`) and a `Variant` property on `Select`, `Combobox`, `MultiSelect` and `DropdownMenu` ([#229](https://github.com/AIDotNet/TKCode.Arc/issues/229)). `Ghost` drops the border, the fill and the minimum width of the trigger at rest (the border keeps its thickness, so nothing shifts) and fills with `SurfaceMuted` on hover, press and open; the keyboard focus ring stays. It has a tighter horizontal padding from the new token property `GhostTriggerPadding` (8, compact 6) on `SelectToken`, `ComboboxToken` and `MultiSelectToken`. On `DropdownMenu` the built-in trigger button uses `ButtonVariant.Ghost` instead of `Secondary`. The defaults are unchanged (`Outline`).
- `DropdownMenu.Size` (`ControlSize`) for the built-in trigger button. Its default is `Small`, not `Medium` as on most controls, because the trigger was always a small button, so the default look does not change.
- The select triggers get the `:ghost` and `:raised` pseudo-classes (`Select.GhostPseudoClass`, `Select.RaisedPseudoClass`, and the same constants on `Combobox`, `MultiSelect`; `DropdownMenu.GhostPseudoClass`).
- `MarkdownServices.ImageMaxSize` (`TKCode.Arc.StreamMark`): an inherited attached `Size?` that caps how large Markdown images show, for example `320×280` on a chat view to show them as thumbnails. Images shrink to fit the box keeping their aspect ratio (never enlarged), `width`/`height` attributes included, and are decoded at the shrunk size, so only thumbnail-sized bitmaps stay in memory; clicking one still opens the viewer with the original. Null (the default) keeps today's behavior (only the available width limits them); a dimension that is not a positive finite number is not limited. `RenderContext.ImageMaxSize` carries it to the views.
- `ImagePipeline.TryGetPixelSize` (`TKCode.Arc.StreamMark`) also reads the header of a local `file:` image under `ImagePolicy.AllowedFileRoots` (at most 64 KB, no decode), so local images get the right placeholder aspect before they load, and a tall one limited by `ImageMaxSize` is decoded at its thumbnail width from the start.

### Fixed

- `Select`, `Combobox` and `MultiSelect`: the resting fill, border (and padding, chevron margin and chip fill on `MultiSelect`) of the trigger were written as local values on the template, so the hover, pressed, open, focus and `:has-selection` styles of the theme could not override them. They are style setters now and those states show as the theme declares them (a `SurfaceMuted` fill and a stronger border while hovered, pressed or open; room for the clear button on a `MultiSelect` with a selection).
- `CodeEditor` (`TKCode.Arc.Editor.Controls`): the hover, parameter hints and problem cards cut their shadow off at the card's rectangle, which left gray patches in the four rounded corners and no soft shadow around the card. The card no longer clips its shadow.
- The `ControlSize` documentation said the heights are 36 / 44 / 50; they depend on the density (36 / 44 / 50, or 28 / 34 / 40 with `ArcDensity.Compact`). Documentation only.

## 1.3.3-preview.2 - 2026-12-01

A patch preview fixing spurious `HoverCard` openings, with no public API changes. Install it with `--version 1.3.3-preview.2` (or `--prerelease`).

### Fixed

- `HoverCard` (`TKCode.Arc`): a trigger appearing or shifting under a stationary pointer (a view rebuild, a layout resize, an `IsVisible` flip) no longer opens the card — the open wait now counts only once the pointer actually moves inside the trigger, and movement of more than 24px while waiting re-arms the delay, so a pointer travelling through the trigger does not open it either. Click, tap and keyboard opening are unchanged.

## 1.3.3-preview.1 - 2026-11-30

A patch preview focused on performance, memory, visual-tree lifecycle cleanup, and C# 13 / 14 / 15 syntax modernization across `TKCode.Arc.Editor`, `TKCode.Arc.Editor.Controls`, and `TKCode.Arc.Editor.Lsp`, with no public API changes. Install it with `--version 1.3.3-preview.1` (or `--prerelease`).

### Changed

- `TKCode.Arc.Editor`:
  - **PieceTree**: inlined `Piece` as a `readonly struct` inside red-black tree nodes, switched `StringBuffer.LineStarts` to geometric capacity growth, rewrote `GetValueInRange2`, `GetLinesRawContent`, and `TextSnapshot.GetText` with `string.Create` directly over buffer spans, and updated whitespace column scans to `GetLineContentSpan` (keeping immediate `CodeEditor.Text` two-way sync intact; 40K-line keystroke latency `-67.2%` from `10.56 ms` to `3.46 ms` and allocation `-52.4%`).
  - **Monarch tokenization & built-in languages**: pre-computed `ResolvedToken` on compiled actions, switched keyword lookups to `FrozenSet<string>` + `GetAlternateLookup<ReadOnlySpan<char>>()` on .NET 9+, added `Regex.EnumerateMatches(ReadOnlySpan<char>)` / `GetStatePartSpan` / `SpanTokenResolver` / stack-allocated `GroupUsesSpan` fast paths, pooled `MonarchModernTokensCollector` via a 2-slot `[ThreadStatic]` pool with inline `Merge` offsets, reused unchanged nested `lineState`, and shared immutable `CompiledLexer` instances across editors (`-98.2%` allocation and `-26.3%` time on 2K-line C#, `-97.6%` allocation on TypeScript, `-86.5%` allocation on embedded HTML/CSS/JS).
  - **Diff engine**: replaced heap `SnakePath` nodes in `MyersDiffAlgorithm` with an `ArrayPool<SnakeNode>` arena, pooled row-major tables and hoisted inner checks in `DynamicProgrammingDiffing`, added zero-allocation `LineSequence.HasAtMostNonWhitespaceChars` and `int[128]` ASCII histograms in `LineRangeFragment`, and reused mapping lists in `ComputeMovedLines` (`5.4×–7.0×` faster and `-79%` to `-80%` allocation on 2K–10K-line diffs).
  - **BracketPairs AST, WordWrap, ViewModel, Guides, Folding, StickyScroll & Minimap**: added SIMD `SearchValues<char>` + ASCII lookup fast paths, immutable short-text `TextTokenCache` flyweights, and pooled `Parser` child lists (`-37.6%` time and `-64.9%` allocation on 5K-line build; `-5.46 MB` steady-state heap on 74K lines); exposed `DecorationsTrees.HasInjectedText`/`IsEmpty` short-circuits, zero-allocation `RepeatedReadOnlyList<T>` inline decorations, `ReadOnlySpan<char>` line-break and indent scanning across `MonospaceLineBreaksComputer`, `GuidesTextModelPart`, `IndentRangeProvider`, and `StickyFoldingRanges`, and empty-decoration/zero-dirty-line short-circuits in `Minimap` (`-46.2%` time and `-83.6%` allocation on 20K-line WordWrap build; `-93.5%` allocation on viewport indent guides).
  - **C# 13 / 14 / 15**: adopted C# 15 `closed` hierarchies on internal AST/event/expression/markdown types (with an `IsClosedTypeAttribute` polyfill for `net8.0`/`net10.0`), `[with(capacity: ...)]` collection expressions, and `SyncLock` in `Suggest` / `CodeActionService`.
- `TKCode.Arc.Editor.Controls`: eliminated redundant per-frame `GetViewportViewLineRenderingData` queries in `CodeEditorView`, removed LINQ/concat overhead in decoration palette and Z-index paths, added scratch reuse and zero-allocation `ComputeGutterWidth()`, dropped the redundant `_glyphs` array and vectorized ASCII detection in `CodeEditorShapedLine`, cached line-number strings and minimap decoration brushes (`-39.7%` hot-scroll frame allocation; `-17%` to `-19%` per-instance heap across 10 editors).
- `TKCode.Arc.Editor.Lsp`: switched `MessageReader` to `ValueTask` with a synchronous buffered header fast path and `Utf8Parser`, and `MessageWriter` to stack-allocated `Utf8Formatter` framing (`-43.4%` time and `-58.0%` allocation on 200-message framing round-trips).

### Fixed

- `CodeEditorMinimap` & `CodeEditorView` (`TKCode.Arc.Editor.Controls`): detach from the visual tree now releases the minimap `WriteableBitmap` and clears transient render caches immediately instead of keeping them alive across tab switches until disposal.

## 1.3.2 - 2026-11-30

Stable release of 1.3.2, consolidating `1.3.2-preview.1` through `1.3.2-preview.8` along with additional stability, performance, and memory-management fixes across `TKCode.Arc`, `TKCode.Arc.Core`, `TKCode.Arc.StreamMark`, `TKCode.Arc.Blocks`, `TKCode.Arc.Mobile`, `TKCode.Arc.Workflow`, `TKCode.Arc.Pdf`, `TKCode.Arc.Video`, and `TKCode.Arc.Audio.Native`.

### Highlights

- **New packages**: `TKCode.Arc.Editor`, `TKCode.Arc.Editor.Controls`, `TKCode.Arc.Editor.Lsp`, and `TKCode.Arc.QrCode`.
- **Mobile**: 12 new touch controls, `TabbarItem` badges, Android back coordination, soft-keyboard avoidance, and cross-platform `Haptics`.
- **Controls & Foundation**: `TextContextMenu` default right-click menu on text inputs and `SelectableTextBlock`, `FontWeight` propagation and `ArcViewport` width capping on select menus, JSON language file support, and `WorkflowNode.PortLayout`.
- **Stability & Performance**: Visual-tree detachment cleanup, StreamMark cache/lifetime fixes, `MotionValue` allocation reductions, and `WorkflowCardShadow` performance improvements.

## 1.3.2-preview.8 - 2026-11-29

A patch preview introducing the standalone `TKCode.Arc.QrCode` package: zero-dependency, NativeAOT-safe ISO/IEC 18004 QR Code Model 2 encoding (`TKCode.Arc.Qr`) and the Arc-styled `QrCode` control (`UseArcQrCode()`) depending only on `TKCode.Arc.Core` so it works across both desktop and mobile apps. No existing public API changes. Install it with `--version 1.3.2-preview.8` (or `--prerelease`).

### Added

- `TKCode.Arc.QrCode` (new package, depends only on `TKCode.Arc.Core`; registered with `UseArcQrCode()`):
  - Pure .NET encoding engine (`TKCode.Arc.Qr`): `QrEncoder` (ISO/IEC 18004 Model 2, versions 1–40, L/M/Q/H error correction, GF(256) log/exp table Reed-Solomon, optimal Numeric/Alphanumeric/UTF-8 Byte DP segmentation, automatic ECC boosting, 8-mask penalty evaluation), immutable `QrMatrix`, `QrEncodeOptions`, `QrEncodeResult`, structured `QrPayload` builders (`WiFi`, `Totp`, `MailTo`, `Phone`, `Sms`, `Geo`, `VCard`), and streaming `QrSvgExporter`.
  - `QrCode` control and `QrCodeToken` (`TKCode.Arc`): `Small` / `Medium` / `Large` sizes (with `Compact` density support), `Bordered` / `Borderless` variants, device-pixel-snapped cached `StreamGeometry` rendering with `Square` / `Rounded` / `Dots` modules and independent `FinderShape` / `FinderBrush`, `Scannable` (default dark-on-light across themes) and `Adaptive` color schemes, safe center icon module excavation (`IconSource` / `CenterContent` with automatic `High` ECC floor), lazy localized `Status` overlays (`Active`, `Loading`, `Expired`, `Scanned`, `Error`) with keyboard-accessible refresh (`Refreshed`, `RefreshCommand`), privacy-preserving `AccessibleLabel` (never announces `Value` verbatim), `QrCodeLangResourceKind` (`en-US`, `zh-CN`, `zh-TW`), and `ToSvg()` / `RenderToBitmap()` / `CopyValueAsync()` export helpers.

## 1.3.2-preview.7 - 2026-11-29

A patch preview for [#211](https://github.com/AIDotNet/TKCode.Arc/issues/211), [#212](https://github.com/AIDotNet/TKCode.Arc/issues/212), [#214](https://github.com/AIDotNet/TKCode.Arc/issues/214) and [#218](https://github.com/AIDotNet/TKCode.Arc/issues/218): propagates `FontWeight` to dropdown menu options and menu width measurement across `Select`, `Combobox`, `MultiSelect`, `Cascader` and `TreeSelect`, adds the default localized Copy / Select all right-click menu to `SelectableTextBlock`, and caps select menus against `ArcViewport`. No existing public API changes. Install it with `--version 1.3.2-preview.7` (or `--prerelease`).

### Added

- `SelectableTextBlock` (`TKCode.Arc`, including `DecoratedTextBlock` and `CodeBlock`): shows the default localized Arc right-click / context-menu-key menu (`TextContextMenu`) with Copy and Select all, preserving selection while the menu is open. An app `ContextMenu`, `ContextFlyout` or `arc:ContextMenu.Menu` replaces it, and the inherited `TextContextMenu.IsEnabled` turns it off ([#211](https://github.com/AIDotNet/TKCode.Arc/issues/211)).

### Fixed

- `Select`, `Combobox`, `MultiSelect`, `Cascader` and `TreeSelect` (`TKCode.Arc`): `FontWeight` set on the control or inherited from an ancestor now applies to dropdown menu options (and updates dynamically at run time) and is included when measuring menu and column widths; `MorphSelect` keeps its default `Medium` option weight ([#218](https://github.com/AIDotNet/TKCode.Arc/issues/218)).
- `Select`, `Combobox`, `MultiSelect` and `TreeSelect` (`TKCode.Arc`): the menu's width cap is now the viewport (`ArcViewport`: an `ArcViewportHost` such as a phone preview, otherwise the window) less 16 px on each side, instead of always the window, so a menu inside a narrow host no longer grows past it. The new menu-width properties also show their real descriptions in the API docs ([#212](https://github.com/AIDotNet/TKCode.Arc/issues/212), [#214](https://github.com/AIDotNet/TKCode.Arc/issues/214)).

## 1.3.2-preview.6 - 2026-11-27

A patch preview for [#211](https://github.com/AIDotNet/TKCode.Arc/issues/211), [#212](https://github.com/AIDotNet/TKCode.Arc/issues/212), [#213](https://github.com/AIDotNet/TKCode.Arc/issues/213), [#214](https://github.com/AIDotNet/TKCode.Arc/issues/214) and [#215](https://github.com/AIDotNet/TKCode.Arc/issues/215), plus mobile, localization and rendering updates: expands `TKCode.Arc.Mobile` with 12 new touch controls, `TabbarItem` badges, Android back coordination, soft-keyboard avoidance and cross-platform `Haptics`; adds JSON language file support to `TKCode.Arc.Foundation` localization; adds default right-click context menus to text inputs, auto-widening select menus with trimmed-option tooltips, localized `RichTextEditor` UI and per-step `WorkflowNode.PortLayout`; and cuts per-frame work and memory for AI mascots in `TKCode.Arc.Special`. No existing public API changes. Install it with `--version 1.3.2-preview.6` (or `--prerelease`).

### Added

- Mobile component library expansion and platform compatibility (`TKCode.Arc.Mobile`, `TKCode.Arc.Mobile.iOS`):
  - Platform compatibility: built-in Android system back coordination (`TopLevel.BackRequested`, modal overlays prioritized LIFO above `NavigationStack`, non-dismissible modals absorbing back), soft-keyboard avoidance for `Sheet`, `ActionSheet`, `ModalPage` and `Toast`, and cross-platform `Haptics` / `IHapticsPlatform` / `HapticKind` abstraction with `IosHapticsPlatform` auto-wired in `ArcAppDelegate<TApp>`.
  - New mobile controls: `SwipeableRow` (+ `SwipeRowAction`), `ModalPage` (`Sheet` / `FullScreen`), `TextArea`, `NumberStepper`, `WheelPicker`, `DateWheelPicker` (`Date` / `Time` / `DateTime`), `TouchSlider`, `PinInput`, `InfiniteScroll`, `SideDrawer` (`Left` / `Right`), `BannerNotification` (`Neutral` / `Info` / `Success` / `Warning` / `Danger`) and `CarouselPager`.
  - `TabbarItem.Badge` and `TabbarItem.ShowBadgeDot` for numeric badges and unread indicator dots on bottom tabs.
- JSON localization files (`TKCode.Arc.Foundation`, `TKCode.Arc.Foundation.Generators`): `[LanguageCatalog]` enums now accept `Localization/<language>.json` alongside `Localization/<language>.xlf`, supporting both flat single-catalog maps (resolved automatically by directory or via `"$catalog"`) and multi-catalog maps keyed by the enum's full name, optional `"$schema"` / `"$language"` / `"$sourceLanguage"` metadata, and `[LanguageCatalog(SourceLanguage = "...")]` (default `en-US`) with full `ARCF020`–`ARCF027` build-time validation and identical AOT-safe generated code.
- `Select`, `Combobox`, `MultiSelect` and `TreeSelect` (`TKCode.Arc`): new `MenuMinWidth` (public on `Select`, where it was internal), `MenuMaxWidth` and `ShowTrimmedOptionToolTip` (default true; an option whose text is still trimmed shows its full text in a tooltip on hover) ([#212](https://github.com/AIDotNet/TKCode.Arc/issues/212), [#214](https://github.com/AIDotNet/TKCode.Arc/issues/214)).
- Text inputs (`TKCode.Arc`: `Input`, `Textarea`, `PasswordField`, `SearchField`, `NumberField`, `MoneyInput`, `PhoneInput`, `DatePicker`) show a default right-click / context-menu-key menu with Undo, Redo, Cut, Copy, Paste and Select all, localized in en-US, zh-CN and zh-TW; items are disabled when they do not apply, and `PasswordField` never copies. An app `ContextMenu`, `ContextFlyout` or `arc:ContextMenu.Menu` replaces it; `IsDefaultContextMenuEnabled`, or the inheritable `TextContextMenu.IsEnabled` on a window or form, turns it off ([#211](https://github.com/AIDotNet/TKCode.Arc/issues/211)).
- `WorkflowNode.PortLayout` (`TKCode.Arc.Workflow`; `WorkflowLayoutDirection?`, default null = the canvas's `LayoutDirection`) puts a step's ports on its top and bottom or its left and right sides; edges (a mixed Bezier takes its handles from each end's own side, a mixed Step is one rounded elbow), the connect preview, port hit-testing and the clipboard JSON follow it per step. Auto layout still follows the canvas ([#213](https://github.com/AIDotNet/TKCode.Arc/issues/213)).

### Changed

- `Select`, `Combobox`, `MultiSelect` and `TreeSelect` menus are no longer exactly as wide as the field: they widen to fit their widest option (the first 200 are measured, with row padding, icon and check slot), at least as wide as the field and `MenuMinWidth`, at most `MenuMaxWidth` and the window width less 16 on each side. The field keeps its own size ([#212](https://github.com/AIDotNet/TKCode.Arc/issues/212), [#214](https://github.com/AIDotNet/TKCode.Arc/issues/214)).
- `RichTextEditor` (`TKCode.Arc`): its menus (slash commands, turn-into, table, code language), toolbar and find bar text, the default placeholder and block hint, accessible names and screen-reader announcements are localized resources that follow `ArcLanguage` (en-US, zh-CN, zh-TW); slash search matches the localized label and keywords as well as the English ones. An app-set `Placeholder` or `BlockHint` is shown unchanged. New generated catalog `RichTextEditorLangResourceKind` ([#215](https://github.com/AIDotNet/TKCode.Arc/issues/215)).
- AI mascots (`TKCode.Arc.Special`) draw with less work per frame and keep less memory; how they look is unchanged apart from anti-aliased edge pixels. `AiMascot` draws its form shade as one fixed crescent instead of clipping an ellipse to the body every frame (2x CPU raster time per frame down 24-40% in every status, 100 animated mascots 5.4 to 3.5 ms a frame). `PixelMascot` draws its 24 x 24 sprite as one bitmap with nearest-neighbor scaling instead of about a hundred rectangles (managed memory per mascot 43 to 13 KB, and a cheaper frame on a 1x window; a sprite change costs about 10-15 us more to rasterize on the 2x CPU path). `CubeMascot` draws each face as a unit square through the face's frame instead of rebuilding its path every frame (about 2 KB less allocated per frame, 21 to 16 KB per mascot). `GhostMascot` strokes its thinking swirl as one path instead of twenty segments. `AiSpark`'s Mark and Avatar variants no longer build the Pill's label parts (47 to 32 KB per spark); switching `Variant` to or from Pill at run time now applies the Pill's own template, so the mark restarts its motion from the current status. No public API changes.

## 1.3.2-preview.5 - 2026-11-26

A patch preview that cuts memory: the modal backdrop blur in `TKCode.Arc.Core` becomes a one-time blurred snapshot instead of a per-frame blur `Effect` on the whole window (about 100 MB less GPU memory on a Retina Metal window in a long session, about 1.5 MB while a blurring modal is open), and `TKCode.Arc.StreamMark.TextMate` stops compiling Markdown and its ~48 fenced languages into grammars that embed it (a shell snippet: about 66 MB to 14 MB of managed memory). No public API changes. Install it with `--version 1.3.2-preview.5` (or `--prerelease`).

### Changed

- Modal backdrop blur (`TKCode.Arc.Core`; `Dialog`, `Drawer`, `Card`, `CommandPaletteDialog` and every `ModalPresence` with a `BackdropBlur`): instead of setting a blur `Effect` on the window content, which re-blurs the whole window on every frame, the modal stack now takes one half-size snapshot of the content when the first blurring modal opens, blurs it once (with its edges extended so the window edges stay covered) and shows it scaled up at the bottom of the overlay layer, fading it with the scrim. On a Retina Metal window the old blur took several window-sized scratch textures per frame (3072x2048, about 24 MB each) that the Metal driver kept after the modal closed, about 100 MB of GPU memory in a long session; the snapshot is about 1.5 MB and is released when the last blurring modal closes. Stacked modals share one snapshot, blurred by the strongest radius; a new snapshot is taken when the content is resized. The content behind a blurred backdrop no longer updates while the modal is open. No public API changes.

### Fixed

- `TKCode.Arc.StreamMark.TextMate`: grammars other than Markdown no longer embed `text.html.markdown`. TextMate compiles every grammar a grammar can reach, and Markdown embeds about 48 fenced-code languages, so highlighting a shell snippet (whose heredocs embed Markdown, Ruby, Python and HTML) compiled 49 grammars and about 20,600 rules, about 66 MB of managed memory; it now compiles about 4,800 rules, about 14 MB (F#: 20,700 rules to 335). Only the colouring of Markdown embedded in other languages (shell heredocs, F# doc comments) is lost; Markdown itself still highlights its fenced code.

## 1.3.2-preview.4 - 2026-11-26

A patch preview for [#202](https://github.com/AIDotNet/TKCode.Arc/issues/202), [#204](https://github.com/AIDotNet/TKCode.Arc/issues/204), [#205](https://github.com/AIDotNet/TKCode.Arc/issues/205), [#207](https://github.com/AIDotNet/TKCode.Arc/issues/207), [#208](https://github.com/AIDotNet/TKCode.Arc/issues/208), [#209](https://github.com/AIDotNet/TKCode.Arc/issues/209) and [#210](https://github.com/AIDotNet/TKCode.Arc/issues/210): fixes memory and disposal retention in `TKCode.Arc.Dock`, `MenuSurface`, `TKCode.Arc.StreamMark` and `TKCode.Arc.StreamMark.TextMate`, exposes the shared TextMate highlighter in `TKCode.Arc.Highlighting`, adds NativeAOT/trim-safe selective registration for `TKCode.Arc.Blocks` and `TKCode.Arc.Special`, and ships Compact density (`ArcDensity`), `ProgressRing`, and horizontal/borderless `RadioGroup` modes. No existing public API changes. Install it with `--version 1.3.2-preview.4` (or `--prerelease`).

### Added

- Selective trim/NativeAOT-safe registration (`TKCode.Arc.Foundation.Generators`, `TKCode.Arc.Blocks`, `TKCode.Arc.Special`): the foundation generator now emits a `.cctor`-free `ArcGeneratedThemeAssets` class with per-theme factory methods, and `UseArcBlocks(Action<ArcBlocksBuilder>)` / `UseArcSpecial(Action<ArcSpecialBuilder>)` register only the selected controls, tokens, and compiled XAML themes without rooting the assembly-wide asset table ([#210](https://github.com/AIDotNet/TKCode.Arc/issues/210)).
- `ArcHighlighting.SharedHighlighter` (`TKCode.Arc.Highlighting`): exposes the shared `TextMateSyntaxHighlighter` instance used by `UseArcHighlighting()`, allowing host apps to reuse the same Light+ grammar registry and Oniguruma native heap instead of instantiating a second highlighter ([#209](https://github.com/AIDotNet/TKCode.Arc/issues/209)).
- Compact density theme axis (`ArcDensity`, `ArcThemeBuilder.Compact()`, `ArcThemeScope.Density`) ([#205](https://github.com/AIDotNet/TKCode.Arc/issues/205)).
- `ProgressRing` control and horizontal / borderless `RadioGroup` modes ([#202](https://github.com/AIDotNet/TKCode.Arc/issues/202), [#204](https://github.com/AIDotNet/TKCode.Arc/issues/204)).

### Fixed

- `TKCode.Arc.Dock` & `MenuSurface` (`TKCode.Arc`): `DockWorkspace._known` now tracks closed panes via `WeakReference<DockPane>` alongside a `HashSet<string>` of closed pane IDs so closed dynamic panes and their `Content` visual trees are garbage-collected while `SaveLayout()` preserves closed IDs and live strong-referenced panes remain restorable; `DockWorkspace.Flush()`, `DockLayout.FinishClose()` and `MenuSurface.OnPopupClosed()` also clear stale `_recentDocumentGroup`, `_paneBeforeFlyout`, `PlacementTarget` and `OverlayInputPassThroughElement` references ([#207](https://github.com/AIDotNet/TKCode.Arc/issues/207)).
- `TKCode.Arc.StreamMark`: `TextSegmentView`, `CodeBlockView`/`CodeTextView`, `DiffBlockView`/`DiffBodyView`, `DiagramBlockView` and `MathBlockView` now dispose cached `TextLayout` / `SegmentLayout` native resources, timers, and `CancellationTokenSource` instances when detached from the visual tree and lazily rebuild on re-attach; `TranscriptPanel` unsubscribes collection and document `SnapshotReady` handlers on detach ([#208](https://github.com/AIDotNet/TKCode.Arc/issues/208)).
- `TKCode.Arc.StreamMark.TextMate`: `TextMateHighlightSession.TokenizeLine` now passes a single-line substring slice to `OnigRegExp` instead of a slice over the full multi-line document string, preventing `OnigRegExp._lastSearchString` from pinning large multi-line code buffers while keeping intra-line regex caching active ([#209](https://github.com/AIDotNet/TKCode.Arc/issues/209)).

## 1.3.2-preview.3 - 2026-11-25

A patch preview focused on performance, memory and binary size across the library using C# 13, 14 and 15 features, with no public API changes: `TKCode.Arc.Editor.Lsp` moves its 16 untagged LSP 3.17 unions from `JsonElement` to C# 15 `union` types with a unified zero-allocation `System.Text.Json` 11 classifier, cutting DLL size by ~106 KB and speeding up batch decoding by up to 2.89× (`Completion`, `DocumentSymbols`, `Diagnostics`, `InlayHints`); `TKCode.Arc.Editor`, `TKCode.Arc`, `TKCode.Arc.StreamMark`, `TKCode.Arc.StreamMark.RaTeX`, `TKCode.Arc.Graphics3D`, `TKCode.Arc.Workflow`, `TKCode.Arc.AdvancedCharts`, `TKCode.Arc.Blocks` and `TKCode.Arc.Special` adopt internal C# 15 `union` types, `System.Threading.Lock`, `params ReadOnlySpan<T>`, `JsonSourceGenerationMode.Metadata`, explicit state enums, `field` and null-conditional assignments (`-181.5 KB` combined Release DLLs on `net11.0`, `-160.3 KB` generated `.g.cs`, `-12,441` LOC). Install it with `--version 1.3.2-preview.3` (or `--prerelease`).

### Changed

- `TKCode.Arc.Editor.Lsp`: replaced 16 untagged `JsonElement` LSP 3.17 union properties with C# 15 `union` types backed by a unified zero-allocation `JsonTypeClassifierFactory` on `net11.0` (with AOT-safe fallback converters on `net8.0` and `net10.0`), enabled `JsonSourceGenerationMode.Metadata` on `LspJsonContext`, converted 86 protocol DTOs from `record` to `sealed class`, and removed unused protocol types (`-16.7%` DLL size on `net11.0`, up to `2.89×` faster batch decoding and `-51.6%` GC allocation on `Completion`).
- `TKCode.Arc.Editor`, `TKCode.Arc` and `TKCode.Arc.StreamMark.RaTeX`: converted internal discriminated unions (`StringOrMarkdown`, `SemanticTokensOrEdits`, `SemanticTokensDto`, `PendingChange`, `MentionInputSuggestion` and `DrawOp`) to C# 15 `union` types (`-100%` wrapper heap allocation on `SemanticTokensOrEdits`, `-64.8%` allocation on `MentionInput` suggestions) and trimmed ~44 internal `TKCode.Arc.Editor` record types to `sealed class` (`-61 KB` DLL).
- Concurrency, hot paths and state machines: adopted C# 13 `System.Threading.Lock` on `net10.0+` across `TKCode.Arc.Editor`, `TKCode.Arc.StreamMark` and `TKCode.Arc.StreamMark.RaTeX` (19 locks); switched `ContextKeyExpr.And`/`Or`, `HierarchicalKind.Append`, `LspCapabilities` and `TKCode.Arc.Graphics3D` material helpers to `params ReadOnlySpan<T>` (`-47.8%` allocation on `HierarchicalKind.Append`); enabled `JsonSourceGenerationMode.Metadata` on `RaTeX`, `WorkflowClipboard` and `DataGridLayoutState` JSON contexts; replaced raw integer/boolean state fields with explicit `byte` enums in `Jpeg` (`AcRefineState`) and `StreamingDocument` (`WorkerState`); and simplified boilerplate across 14 packages with C# 14 `?.=` / `field` / `extension(...)`.

## 1.3.2-preview.2 - 2026-11-25

A patch preview for [#197](https://github.com/AIDotNet/TKCode.Arc/issues/197), [#198](https://github.com/AIDotNet/TKCode.Arc/issues/198), [#199](https://github.com/AIDotNet/TKCode.Arc/issues/199) and [#201](https://github.com/AIDotNet/TKCode.Arc/issues/201): `ArcWindow` keeps its title bar interactive during in-app modals and removes the duplicate X11 system title bar on Linux, `SettingsPage` / `SettingsSection` support viewport-height stretching and vertical centering, and `UsageMeter` adds `ArcLanguage` localization plus `UsageMeterLabels` overrides. No existing public API changes. Install it with `--version 1.3.2-preview.2` (or `--prerelease`).

### Added

- `ArcWindow.OverlayCoversTitleBar` (`TKCode.Arc`, default `false`): `ArcWindow`'s template now wraps its content in `ArcOverlayHost` (`PART_ContentOverlayHost`) so in-app modal overlays (`Dialog`, `Drawer`, `BottomSheet`) cover only the content area by default—keeping content backdrop blur while leaving `TitleBar` sharp, draggable, and its minimize/maximize/close buttons clickable (including for modals anchored to the window or title bar). Set `OverlayCoversTitleBar="True"` to cover the full window instead; `TitleBar` tooltips, menus and toasts continue to share the window overlay layer ([#197](https://github.com/AIDotNet/TKCode.Arc/issues/197)).
- `UsageMeter` localization (`TKCode.Arc`): new `UsageMeterLangResourceKind` (`ArcLanguage` built-in `en-US`, `zh-CN` and `zh-TW` resources with automatic refresh on runtime language changes) and `UsageMeter.Labels` (`UsageMeterLabels`) for custom overrides of summary captions, status badges, default legend labels and accessibility text. Existing English defaults and explicit `FreeLabel` / `OverLabel` values stay backward compatible ([#199](https://github.com/AIDotNet/TKCode.Arc/issues/199)).

### Fixed

- `ArcWindow` on Linux X11 (`TKCode.Arc`): while `ExtendClientAreaToDecorationsHint` is `true`, the theme now sets `WindowDecorations="BorderOnly"` on Linux (at theme priority so explicit local values still win, and reverting to `Full` when extended client area is turned off) and adds `:frame-edge` (`ArcWindow.FrameEdgePseudoClass`) to draw a 1 px border in the normal state, removing the duplicate server-side title bar on X11 window managers such as `ukwm` while keeping Avalonia's edge resize grips active ([#201](https://github.com/AIDotNet/TKCode.Arc/issues/201)).
- `SettingsPage` and `SettingsSection` (`TKCode.Arc.Blocks`): replaced the nested vertical `StackPanel` containers in `SettingsPageTheme.axaml` (`PART_ContentStack` and the `SettingsSection` template) with `Grid` layouts and bound `SettingsSection`'s `PART_ContentPresenter` to `VerticalContentAlignment` (default `Stretch`), so section content shorter than the viewport can vertically center, stretch, or anchor footers with `*`-sized rows while taller content continues to scroll normally and preserve `PART_SaveBarRoom` spacing when dirty ([#198](https://github.com/AIDotNet/TKCode.Arc/issues/198)).

## 1.3.2-preview.1 - 2026-11-24

A preview of the new code editor: three new packages, `TKCode.Arc.Editor` (an engine ported from the Monaco editor, the editor of Visual Studio Code), `TKCode.Arc.Editor.Controls` (`CodeEditor` and `DiffEditor`, enabled with `UseArcCodeEditor()`) and `TKCode.Arc.Editor.Lsp` (a Language Server Protocol client). `CodeEditor` highlights the 89 languages of the Monaco editor and has Monaco's editing features: find and replace, folding, multiple cursors, snippets, a minimap, sticky scroll and, from a language server, completion, hovers, problems, navigation, rename and code actions. `DiffEditor` compares two texts side by side or inline. This preview also carries the fixes and additions for [#186](https://github.com/AIDotNet/TKCode.Arc/issues/186) to [#195](https://github.com/AIDotNet/TKCode.Arc/issues/195) (`Tabs` card variant and closable tabs, `TimePicker` seconds, picker prefix icons, `Sidebar` section header content, native glass backdrops and several fixes). No existing public API changes. Install it with `--version 1.3.2-preview.1`.

### Added

- `TKCode.Arc.Editor` (new package): a code editor engine for .NET ported from the Monaco editor (vscode commit b57d5c9e, MIT) with its unit tests and no UI dependency: the piece tree text model with undo, find and decorations, cursors and the view model (word wrap, hidden areas, injected text), the Monarch tokenizer with the 89 built-in languages of monaco-editor and Monaco's themes, bracket pairs, indent guides, language feature providers, markers and the diff algorithms. Its types stay internal until their shape settles; `TKCode.Arc.Editor.Controls` is the public face.
- `TKCode.Arc.Editor.Controls` (new package): `CodeEditor`, the Avalonia control over the editor engine, enabled with `UseArcCodeEditor()`. A first version: `Text` (two-way), `LanguageId`, `IsReadOnly`, `TabSize`, `InsertSpaces`, `WordWrap`, `ShowLineNumbers`, `ShowIndentGuides`, `SmoothScrolling` and `TextChanged`; Monaco's keybindings for moving, selecting, deleting, undo and redo; typing with auto-closing pairs and auto-indent of the language configuration; column selection with one cursor per line (Ctrl+Shift+Alt with the arrows); mouse selection (click, drag, double and triple click, Shift+click), wheel scrolling and the clipboard. Its look comes from Arc tokens and `CodeEditorToken` (`LineHeightRatio`, `CursorWidth`, `GutterPadding`, `GutterLeadingPadding`, `MinHeight`, `IndentGuideWidth`). Input methods compose at the cursor (the composition is drawn inline and is not part of the document until committed). Alt+click adds a cursor, Alt+Shift or middle-button drag selects a column, double- and triple-click drags extend by words and lines, the line numbers select lines, and dragging past the edge scrolls. Drawing is layered, so a cursor blink redraws only the cursors; ASCII lines are drawn straight from the font's glyphs and other text (CJK, emoji, right-to-left) is shaped, with cursors and clicks following the shaped glyphs. Overlay scroll bars in Arc's look follow the scroll position (Shift with the wheel scrolls sideways), and `SmoothScrolling` animates the wheel and scrolling to the cursor, as Monaco's `smoothScrolling`. `LanguageId` takes any of the 89 languages of the Monaco editor (generated from monaco-editor's definitions), by id or by name, and highlights them with the engine's Monarch tokenizer in Monaco's light or dark colors after the editor's appearance; the visible lines are colored first and the rest in idle time. Brackets are matched with Monaco's incremental bracket pair tree (brackets in strings and comments do not count) and colored by nesting level in Monaco's bracket colors, with unmatched closing brackets in red. Indent guides mark each indentation level, with the guide of the block the cursor is in drawn stronger (`ShowIndentGuides`, on by default; Monaco's `guides.indentation`); blank lines take the level of the code around them, and in off-side languages such as Python and YAML the level of the code below. The indent size follows `TabSize`, as Monaco's `indentSize: 'tabSize'`.
- `CodeEditor` editing features, as in Monaco (Ctrl stands for Cmd on macOS):
  - Find and replace: Ctrl+F opens a find widget in the top right corner (match case, whole word, regular expression, find in selection, the match count) and Ctrl+H adds a replace row (preserve case, replace, replace all); F3 / Shift+F3, Alt+Enter selects every match.
  - Code folding from indentation, `#region` markers and folding range providers, with chevrons in the gutter, a `⋯` after folded lines and Monaco's folding commands (Ctrl+Shift+[ / ], Ctrl+K Ctrl+0, Ctrl+K Ctrl+J, fold levels, regions, block comments). New `Folding` (default true).
  - Line operations (copy, move, duplicate, delete, sort, join, transpose, trim, case transforms, insert line above / below), toggle line and block comments (Ctrl+/, Shift+Alt+A), go to and select to bracket with the matching bracket highlighted, indentation commands (convert, reindent, auto-indent on paste), expand / shrink selection, cursor undo (Ctrl+U).
  - Multiple cursors from the keyboard (Ctrl+Alt+Up / Down, Ctrl+D, Ctrl+K Ctrl+D, Ctrl+Shift+L, Shift+Alt+I), highlights of the other occurrences of the selection and of the symbol under the cursor, copy and paste per cursor, dragging selected text to move or copy it and dropping text from other applications, clickable links (Ctrl+click; the new `LinkOpening` event lets the app open them), and invisible or look-alike characters boxed.
  - Snippets in Visual Studio Code's syntax (tab stops, placeholders, choices, variables, transforms): `InsertSnippet(string)`, Tab / Shift+Tab between tab stops.
  - A minimap at the right edge (`ShowMinimap`, default true) and an overview ruler marking the cursor, problems and highlights.
  - Sticky scroll (`StickyScroll`, `StickyScrollMaxLineCount`), color swatches before CSS colors that open a color picker (`ColorDecorators`), Format Document / Selection (Shift+Alt+F, Ctrl+K Ctrl+F) with `FormatOnType` and `FormatOnPaste`, and linked editing of HTML tag pairs (`LinkedEditing`).
  - Language features from providers (the new `TKCode.Arc.Editor.Lsp` package connects a language server): completion while typing or on Ctrl+Space with Monaco's fuzzy ranking and words of the document as a fallback, hovers with Markdown and problems, squiggles for errors and warnings with F8 / Shift+F8 to step through them, parameter hints, code actions with a lightbulb (Ctrl+.), rename (F2), go to definition / declaration / type definition / implementations / references (F12, Ctrl+click, Shift+F12) and their peek views, code lenses, inlay hints, inline completions as ghost text (Tab accepts), and semantic token colors.
  - Accessibility and touch: the editor is an edit control for screen readers (its value is the document, and the line or selection is read out as the cursor moves); `TabFocusMode` (Ctrl+M) makes Tab move the focus instead of indenting; on touch screens a tap places the cursor, a long press selects a word with handles to drag, and a finger scrolls with momentum.
  - New `CodeEditorToken` geometry: `HoverMaxWidth`, `HoverMaxHeight`, `HoverRowPadding`, `ColorPickerPadding`, `ColorPickerWidth`, `StickyScrollBorderThickness`, `OverviewRulerWidth`, `MinimapMaxColumn`, the minimap slider's opacities and `FoldingWidth`.
- `DiffEditor` (new, `TKCode.Arc.Editor.Controls`): shows the differences between two texts like Monaco's diff editor, side by side with aligned lines or inline (`RenderSideBySide`), with changed lines and characters highlighted, moved blocks, an overview ruler of the changes, arrows that revert a change, F7 / Shift+F7 between changes and long unchanged regions collapsed (`HideUnchangedRegions`). `OriginalText`, `ModifiedText` (two-way), `LanguageId`, `IgnoreTrimWhitespace`, `IsReadOnly`, the `DiffComputed` event and `DiffEditorToken`. The diff is Monaco's algorithm (line and character diff with move detection), computed off the UI thread with a time limit; it matches vscode's results on 406 reference inputs.
- `TKCode.Arc.Editor.Lsp` (new package): a Language Server Protocol client for the code editor. `LanguageClient` talks to any language server over a pair of streams (JSON-RPC 2.0, source-generated serialization, AOT and trimming safe); `CodeEditor.AttachLanguageClient(client, documentUri)` keeps the editor's document in sync incrementally, shows the server's diagnostics and provides its completion, hover, signature help, navigation, highlights, rename, code actions, code lenses, formatting, symbols, folding and selection ranges, semantic tokens, inlay hints, colors and linked editing, each when the server offers it.
- `Sidebar.SectionHeaderTrailingTemplate` and `Sidebar.TrailingPlacement` with the `SidebarTrailingPlacement` enum (`TKCode.Arc.Blocks`): a template for content at the right end of each section heading (add, sort, ...), whose `DataContext` is the section's data (the `SectionsSource` object, or the `SidebarSection`), which takes its own clicks without opening or closing the section, fades on the icon rail and leaves the Tab order there; and `TrailingPlacement="End"` to put a row's `TrailingIcon` / `TrailingTemplate` content at the end of the row instead of right after the label (the default, `AfterLabel`, is unchanged) ([#186](https://github.com/AIDotNet/TKCode.Arc/issues/186)).
- `TimePicker` picks seconds: `Precision` (`TimePickerPrecision.Minute`, the default, or `Second`) shows the seconds on the trigger ("2:35:20 PM", "14:35:20") and in the value, and `SecondStep` (1 to 30, default 1) spaces the seconds. A new `DropDownLayout` (`TimePickerDropDownLayout.Auto`, the default, `List` or `Columns`) chooses between the existing list of every time and a column per part (hours, minutes every `MinuteStep`, seconds every `SecondStep`, and AM / PM on a 12-hour clock); `Auto` keeps the list at minute precision and shows columns at second precision, and `Columns` also shortens a one-minute list from 1440 rows to 24 + 60. In the columns a click applies that part at once and keeps the drop-down open, ArrowUp / ArrowDown / Home / End step the active column, ArrowLeft / ArrowRight move between columns, typed digits (or the AM / PM letter) jump to a value, and Enter closes. The drop-down now aligns with the trigger's left edge, and grows wider than a narrow trigger in the column layout (`TimePickerToken.ColumnMinWidth`, `ColumnGap`, `ColumnOptionInset`). Defaults are unchanged ([#194](https://github.com/AIDotNet/TKCode.Arc/issues/194)).
- `DatePicker` and `TimePicker` prefix icon: `TimePicker.Prefix` (new) and `DatePicker.Prefix` (inherited from `FieldTextBox`, which the template did not forward before) now carry the calendar / clock icon, which the theme builds per picker. Set `Prefix` to other content to replace the icon, or `Prefix="{x:Null}"` to hide it; the prefix slot and its gap collapse ([#195](https://github.com/AIDotNet/TKCode.Arc/issues/195)).
- `GlassBackdrop.Mode` (`GlassBackdropMode.Brush` by default, or `Native`) and `GlassBackdrop.Cache` (a `BackdropEffectCache`, null by default), attached and inherited (`TKCode.Arc.Special`): `Native` makes `GlassCard`, `GlassMenu`, `GlassSegmented` and `GlassTabBar` blur what is behind them with Avalonia 12.2's `Visual.BackdropEffect` instead of a `VisualBrush` copy of `GlassBackdrop.Source`, so no source is needed (a popup menu in the overlay layer included) and a live backdrop is no longer drawn twice per frame. Tint, edge light, sheen and edge sampling stay as they are. Without `Cache` the compositor chooses (retained for a blur), or volatile when `GlassBackdrop.IsLive` is set. The default stays `Brush`: the native mode shows no blur in pictures of the page (`RenderTargetBitmap`, `VisualBrush`), with headless drawing, in a popup in its own window, or inside an element with an `Effect` or `OpacityMask`. The pane's shadow is now drawn above the frost (it still lies outside the shape only) so a native frost does not blur it into its edge ([#188](https://github.com/AIDotNet/TKCode.Arc/issues/188)).
- `Tabs` browser-style tabs (`TKCode.Arc`): `Tabs.Variant` (`TabsVariant.Pill`, the default look, or `TabsVariant.Card`: cards on a full-width strip whose selected card opens into the panel); closable tabs with `TabItem.IsClosable` or `Tabs.AreTabsClosable` (a close button on the selected, hovered and focused tab, middle click, Delete), reported by `Tabs.TabCloseRequested` (`TabCloseRequestedEventArgs` with `Item`, `Index`, `Container`) and `CloseTabCommand` for the app to remove the item; `Tabs.IsAddButtonVisible` with `TabAddRequested` and `AddTabCommand` (the add button follows the last tab and stays in view beside the scroll buttons); `CloseTabLabel` and `AddTabLabel`. When the selected tab is removed the next tab is selected (the previous one at the end) instead of the first, and a selected tab that is not laid out yet (set before the first layout, or just added) is scrolled into view once it is; the arrow keys also skip hidden (`IsVisible="False"`) tabs. New `TabsToken` / `TabItemToken` entries for the card, close and add geometry and colors ([#187](https://github.com/AIDotNet/TKCode.Arc/issues/187)).

### Fixed

- `Tooltip` (`TKCode.Arc`): a control set as `arc:Tooltip.Tip` now inherits the trigger's `DataContext`, as with Avalonia's `ToolTip`, so `{Binding ...}` inside it resolves; it used to resolve against the tip control itself. The cause was `ArcContentSwap` (`TKCode.Arc.Core`) showing controls through its `ContentTemplate`, which makes a presenter set the control's `DataContext` to the control: `ArcContentSwap` now applies `ContentTemplate` to data only and shows a control as itself (so controls such as `Button` and `Badge` that pass their `ContentTemplate` to it show a control content as itself with the inherited `DataContext` too, where a template that did not match controls used to show the control's type name). The tooltip's own text (plain text tips and the label and shortcut of a `FloatingButtonGroupItem` tip) now keeps the bubble's foreground under a host's descendant `TextBlock` style (`Button.my-btn TextBlock`) or an app theme's global `TextBlock` style, which used to turn it dark on the dark bubble ([#190](https://github.com/AIDotNet/TKCode.Arc/issues/190)).
- `WindowCaptionButtons` (and the caption buttons `TitleBar` / `ArcWindow` draw): on Windows, hovering minimize, maximize / restore or close showed two tooltips at once, the system's own (the buttons carry the caption roles, for Snap Layouts) and the Arc one. While the buttons drive a window on Windows, the Arc tooltips now stay off and the system's localized tooltip is the only one; on macOS and Linux, and for buttons that drive no window (`IsPreview`), the Arc tooltips show as before. The roles and Snap Layouts are unchanged ([#191](https://github.com/AIDotNet/TKCode.Arc/issues/191)).
- `ArcGlyph` (and `LucideIcon`): a glyph with no `Foreground` from above drew nothing when that resolved to null, or black (invisible on a dark theme) when nothing set it. It now draws in the theme's text color (the `Foreground` token, following theme changes) in both cases; an inherited or explicit `Foreground` still wins. `ArcGlyph.Foreground` now reads null instead of black where nothing sets it ([#192](https://github.com/AIDotNet/TKCode.Arc/issues/192)).
- `ReorderableList` in a height-limited `ScrollViewer` (or any clipping container): the row being dragged, and its shadow, are no longer cut off by the scroll viewport, also near the edges where auto-scroll starts. While dragging (pointer or keyboard pick-up) the lifted row is drawn in the window's overlay layer (the popup's layer when the list is in a popup) and the row in the list turns transparent as the moving gap; on drop it shows again where it was drawn and settles as before. The other rows still clip, and auto-scroll, insertion positions, `Reordered` and the settle animation are unchanged. Escape, a lost pointer capture or removing the list mid-drag take the preview away. No public API changes ([#193](https://github.com/AIDotNet/TKCode.Arc/issues/193)).
- `ShareSheet`: the button's and the panel's contents no longer jitter by a pixel while the shape springs open or folds back. Layout rounded the shape's place and the face's offset inside it separately, so as the size moved the two roundings took turns; the stage now places each face on the pixel grid from the shape's unrounded corner, and a face stays on the same pixel unless the window's edge pushes the shape ([#189](https://github.com/AIDotNet/TKCode.Arc/issues/189)).

## 1.3.1 - 2026-11-23

The stable patch release of everything shipped in `1.3.1-preview.1` (`Card` hover fix [#174](https://github.com/AIDotNet/TKCode.Arc/issues/174), `ArcThemeBuilder` `FontFamily` overloads [#173](https://github.com/AIDotNet/TKCode.Arc/issues/173)) and `1.3.1-preview.2` (`PdfViewer.Source` binding conversion [#175](https://github.com/AIDotNet/TKCode.Arc/issues/175)), plus the changes that ship here for the first time: `Slider` / `ElasticSlider` bubble visibility ([#176](https://github.com/AIDotNet/TKCode.Arc/issues/176)), `Sidebar` section and expanded-state data binding ([#177](https://github.com/AIDotNet/TKCode.Arc/issues/177)), StreamMark code block typography resources ([#178](https://github.com/AIDotNet/TKCode.Arc/issues/178)), nested block state isolation ([#179](https://github.com/AIDotNet/TKCode.Arc/issues/179)), `MarkdownStream.ShowCaret` ([#180](https://github.com/AIDotNet/TKCode.Arc/issues/180)), and dependency/native updates led by Avalonia `12.2.0`. No existing public API is removed or renamed. Install it without `--prerelease`. The notes of each preview follow below.

### Upgrading from 1.3.0

- Set every `TKCode.Arc*` package to `1.3.1`.
- Avalonia moves from `12.1.6` to `12.2.0` (package range `[12.2.0, 13.0.0)`). Update your application's Avalonia packages to `12.2.0` or any later `12.x` release.
- No existing public API changes; no code changes are required.

### Added

- `Slider.IsBubbleVisible` and `ElasticSlider.IsBubbleVisible` (`TKCode.Arc`, default `true`): set to `false` to hide the floating value bubble / drag tag during pointer interaction and dragging ([#176](https://github.com/AIDotNet/TKCode.Arc/issues/176)).
- `Sidebar.SectionsSource`, `SectionHeaderMember` / `SectionHeaderMemberBinding`, `SectionItemsMember` / `SectionItemsMemberBinding`, `SectionIsCollapsibleMember` / `SectionIsCollapsibleMemberBinding`, `SectionIsExpandedMember` / `SectionIsExpandedMemberBinding`, `SectionIsVisibleMember` / `SectionIsVisibleMemberBinding`, and `IsExpandedMember` / `IsExpandedMemberBinding` (`TKCode.Arc.Blocks`): bind grouped navigation sections and item/section expanded state directly from view-model collections, with `SidebarSection` passthrough, instance preservation across collection updates, and coexistence with `ItemsSource` and explicit `Sections` ([#177](https://github.com/AIDotNet/TKCode.Arc/issues/177)).
- `MarkdownResourceKeys.CodeFontSize` (`"Md.CodeFontSize"`) and `MarkdownResourceKeys.CodeLineHeight` (`"Md.CodeLineHeight"`), with `init` setters on `MarkdownStyle.CodeFontSize` and `MarkdownStyle.CodeLineHeight` (`TKCode.Arc.StreamMark`): override fenced code block font size and line height independently from body typography via Avalonia resources or `MarkdownResourceAlias` ([#178](https://github.com/AIDotNet/TKCode.Arc/issues/178)).
- `MarkdownStream.ShowCaret` (`TKCode.Arc.StreamMark`, default `true`): hide or toggle the streaming caret at construction time or mid-stream from any thread, with immediate repaint on change ([#180](https://github.com/AIDotNet/TKCode.Arc/issues/180)).

### Changed

- Updated dependencies:
  - Avalonia `12.1.6` → `12.2.0` (package range `[12.2.0, 13.0.0)`).
  - Mermaider `0.17.0` → `0.18.0` (`TKCode.Arc.StreamMark.Mermaid`).
  - Template package references (`TKCode.Arc.Templates`): `Microsoft.Extensions.DependencyInjection` `10.0.14` → `10.0.15`, `Microsoft.NET.Test.Sdk` `18.11.0` → `18.12.0`.
  - .NET SDK pin (`global.json`): `11.0.100-rc.2.26504.105` → `11.0.100` (GA).
  - Native and browser assets: PDFium `chromium/8111` → `chromium/8165` (`TKCode.Arc.Pdf.Native`), pdf.js `6.4.299` → `6.5.438` (`TKCode.Arc.Pdf.Browser`), miniaudio `0.11.25` → `0.11.26` (`TKCode.Arc.Audio.Native`), and RaTeX `ae391d72` → `d49c6fad` (`v0.1.16+`, `TKCode.Arc.StreamMark.RaTeX`; dropped local `0001-enclose-border-uses-current-color.patch` now that upstream includes the fix).

### Fixed

- `TKCode.Arc.StreamMark`: nested code, diagram, diff, and collapsible blocks inside containers (such as blockquotes, callouts, lists, and collapsible sections) now isolate their `BlockStateStore` keys per block instead of colliding on the outer segment index, preventing sibling nested blocks from sharing highlight, collapsed, or rendered diagram state ([#179](https://github.com/AIDotNet/TKCode.Arc/issues/179)).

## 1.3.1-preview.2 - 2026-11-23

A patch preview for [#175](https://github.com/AIDotNet/TKCode.Arc/issues/175): `PdfViewer.Source` now follows a binding
to a path, an address or bytes. No existing public API changes. Install it with `--version 1.3.1-preview.2` (or
`--prerelease`).

### Added

- `PdfSourceConverter` (`TKCode.Arc.Pdf`), the type converter of `PdfSource`.

### Fixed

- `PdfViewer.Source` (and `Pdf.Source`) now takes what a view model usually keeps: a binding that gives it a path or
  absolute address (`string`), a `Uri` or the document's bytes (`byte[]`, `ReadOnlyMemory<byte>`) opens that document,
  and a change in the view model opens the new one. Before, only a `PdfSource` reached the property: any other value
  failed to convert, so the viewer stayed empty and did not follow the view model, while the same path written in XAML
  worked ([#175](https://github.com/AIDotNet/TKCode.Arc/issues/175)). The new `PdfSourceConverter` does the conversion;
  an empty or blank string gives no source. A `PdfDocument` you opened yourself still goes to `Document`.

## 1.3.1-preview.1 - 2026-11-21

A patch preview for two issues: a `Card` whose lift replayed when a text box or drop-down inside it took the pointer
([#174](https://github.com/AIDotNet/TKCode.Arc/issues/174)), and the font feedback of
[#173](https://github.com/AIDotNet/TKCode.Arc/issues/173). No existing public API changes. Install it with
`--version 1.3.1-preview.1` (or `--prerelease`).

### Added

- `ArcThemeBuilder` extensions `BodyFontFamily(FontFamily)`, `DisplayFontFamily(FontFamily)`, `MonoFontFamily(FontFamily)`
  and `FontFamily(FontFamily)` (body and display together) set the font family tokens from a `FontFamily` instead of
  a string. A fallback chain such as `"My Sans SC, fonts:Inter#Inter, $Default"` keeps its text, so it parses back to the
  same chain ([#173](https://github.com/AIDotNet/TKCode.Arc/issues/173)).

### Fixed

- `Card`: a descendant that captures the pointer (an `Input`, a `Select` or any drop-down inside the card) no longer ends
  the card's hover while the pointer is still over it, so the lift, border and shadow do not drop and replay on every
  click or selection. The hover ends once the pointer leaves the card, also while a child still holds the capture
  ([#174](https://github.com/AIDotNet/TKCode.Arc/issues/174)).

### Documentation

- The Theming guide has a Fonts section: why `FontFamily` on a window or panel does not reach Arc controls (their themes
  read `BodyFontFamily`), how to set a custom or composite chain, how to override the family for one subtree, and what to
  do when a custom CFF `.otf` font makes a pressed `Button` label shimmer (`IsPressScaleEnabled="False"`, a TrueType or
  subset build of the font). `ArcWindow` already follows `BodyFontFamily`.
- Not changed: the slow `DatePicker` open and `Toast` entrance reported in #173 depend on the font's rasterizing cost
  and could not be reproduced here; the issue asks for a trace.

## 1.3.0 - 2026-11-20

The stable release of everything shipped in `1.3.0-preview.3` and `1.3.0-preview.4`, plus the changes that ship here
for the first time: the rebuilt `ModelTraining` explainer, the new `ArmingSwitch` (Special › Loaders) and a `Drawer`
whose content can fill the panel ([#168](https://github.com/AIDotNet/TKCode.Arc/issues/168)). The previews bring
StreamMark, the streaming Markdown engine under `Markdown` and `ChatThread`, into this repository as four packages
(`TKCode.Arc.StreamMark`, `.StreamMark.TextMate`, `.StreamMark.RaTeX`, `.StreamMark.Mermaid`), replace Markdig with
StreamMark's own incremental parser, and speed streaming up end to end. No public API of a package that shipped in
1.2.0 is removed or renamed. Install it without `--prerelease`. The notes of each preview, with every detail, follow
below.

### Upgrading from 1.2.0

- Set every `TKCode.Arc*` package to `1.3.0`. Avalonia stays on 12.1.6 or a later 12.x.
- Apps that use `Markdown`, `ChatThread` or `TKCode.Arc.Highlighting` need no code change. They now bring
  `TKCode.Arc.StreamMark` (and `TKCode.Arc.StreamMark.TextMate`) instead of the `TKCode.StreamMark.*` packages: remove
  any direct `TKCode.StreamMark.*` reference, or move it to the matching `TKCode.Arc.StreamMark*` package (see
  `1.3.0-preview.3` below); the old and the new packages hold the same types and cannot be used together.
- Arc no longer brings Markdig. An app that used Markdig itself adds its own package reference; StreamMark plugins that
  registered Markdig extensions move to `MarkdownProfileBuilder.AddBlockRule` / `AddInlineRule` (see
  `1.3.0-preview.4` below).
- `ModelTraining` looks and runs differently (see Changed). Its old label texts and token kinds still compile but are
  marked `[Obsolete]` and no longer shown.

### Added

- `Drawer.IsScrollable` (default true) turns the body's built-in scroller off, so content such as a `Grid` with a `*` row
  receives the drawer's remaining height. `Drawer.BodyPadding` sets the spacing around the body; null follows the theme
  ([#168](https://github.com/AIDotNet/TKCode.Arc/issues/168)).
- `ModelTraining`: `ClassNames`, `InputCount`, `HiddenUnits`, `Samples`, `HeldOutSamples`, `Epochs`, `LossFrom`,
  `LossTo`, `Accuracy`, `Target`, `DefaultStep`, `IsCaptionVisible`, `Accent`, `Description`, `CurrentStep` and
  `GoToStep(int)`; `ModelTrainingPhase.Epochs` and `.Evaluate`; `ModelTrainingLabels` texts for the steps, the data
  stacks, the layers, the readouts, the evaluation, the hover details and the step captions (`Steps`, `StepsName`,
  `StepName`, `TrainingSet`, `HeldOutSet`, `Unit`, `SampleCount`, `Input`, `Hidden`, `Output`, `Epoch`, `NoBatch`,
  `StartedAt`, `EpochOf`, `Validation`, `Evaluation`, `TargetReadout`, `Pending`, `Scoring`, `Passed`, `BelowTarget`,
  `TrainingDetail`, `HeldOutDetail`, `InputDetail`, `HiddenDetail`, `OutputDetail`, `EpochsCaption`,
  `EvaluateCaption`); `ModelTrainingToken` geometry for the panel, the chart, the evaluation row and the step bar.
- `ArmingSwitch` (`TKCode.Arc.Special`, Special › Loaders): an aircraft-style guarded switch for an action that must
  never fire by accident (a production release, deleting a workspace). A brushed aluminium plate, drawn in perspective,
  carries a chrome bat toggle under a translucent hinged safety cover and a lamp with a hold ring. Lift the cover (click,
  drag, Enter, Space or the arrows), throw the toggle up until it snaps over centre and the lamp flickers on, then hold
  the lamp for `HoldDuration` (1.2 s, 0.3 to 6 s) to run `ConfirmAction` (`Func<Task<bool>>`; `false` or an exception
  fails). `Status` (`ArmingSwitchStatus`: Safe, Open, Armed, Running, Done, Failed) with `StatusChanged`
  (`ArmingSwitchStatusChangedEventArgs`), `IsCoverOpen` / `CoverOpenChanged`, `IsArmed` / `ArmedChanged`, `Confirmed`;
  `IsAutoSafeEnabled` drops the cover after a success, `IsLocked` refuses every part with a rattle; per-status chip texts
  and hints, `AccentBrush` and `CoverBrush`; `OpenCover()`, `CloseCover()`, `Arm()`, `MakeSafe()`. Closing the cover makes
  an armed switch safe; Escape makes everything safe. Honours reduced and off motion (the hold still fills)
  ([ADR 0047](design/decisions/0047-arc-alignment-design-reference.md),
  [spec](design/components/special/loaders/arming-switch.md)).

### Changed

- `ModelTraining` (TKCode.Arc.Special) is rebuilt to match Arc's Model training (design reference, ADR 0047): no card;
  stacks of training and held-out data, a 3-4-4-2 network on 2.5D plates whose useful connections thicken and take the
  accent, class probabilities, loss and epoch readouts with a loss chart beside the network (under it below 720 px), a
  held-out evaluation that passes its target, a step bar (play / pause and five steps: batch, forward pass, backward
  pass, epochs, evaluate) and a caption. The run loops seamlessly (about 21 s at speed 1); picking a step while playing
  goes on from it, while paused shows its still frame; a mouse resting on a stack or a layer shows a detail and slows
  the run to 0.6×; reduced motion shows the finished run without a play button. The sample task is now a cat / dog
  photo classifier whose loss falls from 0.69 to 0.08 over 12 epochs (the old sample curve fell from 2.30).
  `StepCount` now counts the training steps (batches) the story shows, `Iteration` is the current one,
  `IterationCompleted` is raised after each weight update, `LossValues` is spread evenly over the run, and
  `LearningRate` sets (approximately) how soon the connections strengthen. A playing run always loops, so
  `IsLooping` has no effect; the header-only `Explainer.Model` is not shown.

### Deprecated

- `ModelTrainingLabels.PhaseNames`: use `Steps` (it forwards to it).
- `ModelTrainingLabels.Ready`, `Training`, `Paused`, `Trained` (no status line), `Speed` (no speed control), `Data`,
  `Model`, `Prediction`, `Target`, `StepReadout`, `RateReadout`, `BatchName`, `ReadyCaption`, `LossCaption`,
  `UpdateCaption`, `RepeatCaption` and `DoneCaption`: no longer shown; setting them has no effect (use `TrainingSet`,
  the layer names, `EpochsCaption` and `EvaluateCaption`).
- The `ModelTraining` token kinds `TitleLineHeight`, `HeaderRowHeight`, `CaptionMargin`, `CaptionMinHeight`,
  `ButtonGap` and `SpeedGap` are no longer used; they stay for theme overrides.

### Fixed

- Drawer content stretches to the panel's height: the body is a `Grid` instead of a `StackPanel`, so a `Grid` with a
  `*` row fills the drawer (#168). Actions now sit at the bottom of a short body.
- `TKCode.Arc.StreamMark`: a streaming paragraph that mixes scripts (Chinese and English) breaks its lines the same way
  as the finished paragraph. When one font covered both scripts (or covered neither and no fallback font was found, as
  on Linux without CJK fonts), Avalonia shaped "中文。The renderer" as one Han run, so the English got no kerning,
  while the rows re-laid out during streaming started at a line and got it; the widths differed and so did the line
  breaks. Text runs are now cut where the script changes and each script is shaped on its own, so English after
  Chinese is also kerned in the finished paragraph.

## 1.3.0-preview.4 - 2026-11-20

Replaces Markdig in `TKCode.Arc.StreamMark` with a native two-level incremental Markdown engine (zero third-party parser
dependencies) and lands end-to-end 300 TPS streaming performance optimizations across `TKCode.Arc.StreamMark`,
`TKCode.Arc.StreamMark.RaTeX`, `TKCode.Arc.Markdown` and `TKCode.Arc.Highlighting`. Install it with
`--version 1.3.0-preview.4` (or `--prerelease`).

### Native incremental Markdown engine (Markdig removed)

- `TKCode.Arc.StreamMark` no longer depends on `Markdig` (it now depends on `Avalonia` alone). The new native parser
  (`SourceBuffer`, `BlockParser`, `BlockMaterializer`, `InlineParser`, `ReferenceRegistry`, `IncrementalDocumentParser`)
  commits complete lines once, rolls back only the trailing partial line, freezes stable top-level blocks continuously
  even after link definitions and footnotes, caches completed list items and table rows by reference inside open
  containers, and resolves late link/footnote references selectively without re-parsing the whole document on
  `Complete()`.
- Added static single-shot parsing (`MarkdownParser.Parse`) and a zero-dependency syntax extension API on
  `MarkdownProfileBuilder`: `IBlockSyntaxRule`, `IInlineSyntaxRule`, `BlockSyntaxContext`, `InlineSyntaxContext`,
  `AddBlockRule`, `AddInlineRule`, and dialect toggles (`UseTables`, `UseTaskLists`, `UseStrikethrough`,
  `UseAutoLinks`, `UseFootnotes`, `UseAlertBlocks`, `UseDefinitionLists`, `UseCustomContainers`, `UseMathematics`,
  `UseCjkFriendlyEmphasis`, `UseEmojiShortcodes`, `UseAutoIdentifiers`, `UseSoftlineBreakAsHardline`).
- **Breaking (preview-only API change from `1.3.0-preview.3`)**: Markdig-typed extension hooks in `TKCode.Arc.StreamMark`
  (`StreamMarkPipeline`, `MarkdownProfile.Pipeline`, `MarkdownProfileBuilder.AddMarkdigExtension`, `MapBlock`,
  `MapInline`, `MapContext`, `InlineMapContext`) are removed along with the `Markdig` package reference. Plugins that
  previously registered Markdig extensions now use `MarkdownProfileBuilder.AddBlockRule` / `AddInlineRule` (or the
  built-in dialect toggles such as `UseSoftlineBreakAsHardline()`).

### Streaming & rendering performance (300 TPS)

- **Parser & streaming**: zero-copy chunked `SourceBuffer`, O(1) `CodeBlock` cached line counts, colon-lookback SIMD
  autolink scanning (no longer triggers on `h`/`f`/`m`), cached `FootnotesBlock`, preserved `DocumentSnapshot.Generation`
  on `Finish()` when no late reference invalidates frozen blocks, sliding-head `StreamPacer`, and frame-coalesced
  `MarkdownStream` ingress (reducing UI wakeups from ~300/s to display refresh rate).
- **GPU & code highlighting UI**: `TailFade` draws plain solid-color fading glyphs directly with cached alpha brushes
  instead of per-bucket `PushOpacity` offscreen SaveLayers and stops timer restart churn; `CodeTextView` isolates lines
  into 16-line `CodeStripVisual` bands, caches `GenericTextRunProperties`, and skips `InvalidateMeasure()` on
  highlight-only ticks; `CodeBlockState` throttles open-fence highlighting at 40 ms with incremental line prefix reuse.
- **Layout & virtualization**: `TranscriptPanel` appends tail blocks and code chunks in O(1) without rebuilding all row
  tops, skips `InvalidateMeasure()` on unchanged frames, and preserves full prefix code chunks; `TextSegmentView` reuses
  `InlineTextSource` and guards incomplete streaming inline math before invoking `RaTeX`; `RaTeXMathRenderer` isolates
  parse errors in a separate bounded LRU so partial formulas never evict valid cached layouts; `TableBlockView` and
  `ListBlockView` skip unchanged rows/items in O(1).
- **Arc `Markdown` & `ChatThread`**: `ChatThreadBubbleBody` stays width-saturated across `Complete()` (avoiding the
  `+Infinity` double full-document relayout spike), `ChatThread` avoids arming row-growth spring animations on streamed
  tokens and batches streamed text with a lazy buffer, and `Markdown` skips redundant background safety-net posts during
  active streaming.

## 1.3.0-preview.3 - 2026-11-19

The first published preview of 1.3. 1.3.0-preview.1 and 1.3.0-preview.2 were tagged but never published: preview.1's
StreamMark lacked two performance changes of StreamMark 0.1.2, and preview.2's release build of the RaTeX library
failed for win-arm64 (the Rust and cargo-zigbuild versions are now pinned in `native/toolchain.json`). This preview
brings StreamMark, the streaming Markdown engine under `Markdown` and `ChatThread`, into this repository as four new
packages, and updates Markdig, TextMateSharp and Mermaider. Nothing changes in the API of the other packages. Install
it with `--version 1.3.0-preview.3` (or `--prerelease`).

### StreamMark moves into this repository

StreamMark, the streaming Markdown engine under `Markdown` and `ChatThread`, now lives here instead of in its own
repository, and ships with every Arc release as four packages that share `ArcVersion`:

- **`TKCode.Arc.StreamMark` (new)**: the former `TKCode.StreamMark.Core` and `TKCode.StreamMark.Avalonia` in one
  package (`MarkdownView`, `MarkdownStream`, `TranscriptView`, `MarkdownServices`, the streaming engine). Depends on
  Avalonia and Markdig only; no Arc package and no `UseArc` entry.
- **`TKCode.Arc.StreamMark.TextMate`**, **`TKCode.Arc.StreamMark.RaTeX`** and **`TKCode.Arc.StreamMark.Mermaid` (new)**:
  the former `TKCode.StreamMark.Highlighting.TextMate`, `.RaTeX` and `.Mermaid` plugins. RaTeX carries `libratex_ffi`
  for win/linux/osx × x64/arm64; RaTeX and Mermaid target `net10.0` and `net11.0`.
- The code is StreamMark 0.1.2, the version Arc used until now, so `Markdown`, `ChatThread` and highlighting behave as
  before. Namespaces stay `StreamMark.*`.
- `TKCode.StreamMark.Theme.AtomUI` is not carried over: Arc does not use AtomUI, and hosts map the `Md.*` resources with
  `MarkdownResourceAlias` (Arc's `Markdown` does this for Arc's tokens).

Upgrading:

- Apps that use `TKCode.Arc.Markdown` or `TKCode.Arc.Highlighting` need no change; they now bring
  `TKCode.Arc.StreamMark` / `TKCode.Arc.StreamMark.TextMate` instead of the `TKCode.StreamMark.*` packages. Remove any
  direct `TKCode.StreamMark.*` reference, or replace it as below: the old and the new packages contain the same types
  and cannot be used together.
- Apps that reference StreamMark directly: `TKCode.StreamMark.Core` + `TKCode.StreamMark.Avalonia` →
  `TKCode.Arc.StreamMark`; `TKCode.StreamMark.Highlighting.TextMate` → `TKCode.Arc.StreamMark.TextMate`;
  `TKCode.StreamMark.RaTeX` / `.Mermaid` → `TKCode.Arc.StreamMark.RaTeX` / `.Mermaid`. XAML that names the assembly
  changes `assembly=StreamMark.Avalonia` to `assembly=TKCode.Arc.StreamMark`.

### Dependencies

- Markdig 1.6.0 (was 1.4.0), TextMateSharp and TextMateSharp.Grammars 2.0.5 (was 2.0.4; the `ArcHighlightLanguages`
  grammar index is regenerated and unchanged), Mermaider 0.17.0 (was 0.15.1).
- Svg.Skia and Svg.Animation stay on 5.1.1: 5.2.x needs SkiaSharp 4, and Avalonia 12 ships SkiaSharp 3.
- Roslyn for the source generators stays on 5.9.0, the compiler of the .NET 10 SDK: the generators ship inside
  `TKCode.Arc.Foundation` and `TKCode.Arc.Icons.Lucide`, and a .NET 10 SDK would not load ones built on 5.12.
- Repository only (not in the packages): Microsoft.NET.Test.Sdk 18.12.0. xunit stays on 3.x: Avalonia.Headless.XUnit
  12.1.6 is built on xunit 3, and under xunit 4 the headless test projects find no tests.

Maintainers: StreamMark's rules, code map and history are in `docs/streammark/` (start at `agent-guide.md`); its
standalone changelog is `docs/streammark/CHANGELOG.md`.

## 1.2.0 - 2026-11-19

The stable release of everything shipped in `1.2.0-preview.1` to `1.2.0-preview.6`, plus two changes that ship here for
the first time: the new `TKCode.Arc.Ribbon` package, an Office-style ribbon for command-heavy desktop apps
([#166](https://github.com/AIDotNet/TKCode.Arc/issues/166)), and Avalonia 12.1.6. The previews bring a richer
`TerminalView` and the fixes of the architecture review ([#157](https://github.com/AIDotNet/TKCode.Arc/issues/157)),
public API tracking for every package, field label customization, `CodeMagicMove`, `CelebrateButton`, `FeedbackMorph`
and the `CodeReview` block, and the 3D engine with `Viewport3D` and `ModelViewer` as preview packages
(`TKCode.Arc.Graphics3D*`, whose API stays preview-grade). No public API is removed or renamed. Install it without
`--prerelease`. The notes of each preview, with every detail and issue link, follow below.

### Upgrading from 1.1.1

- Set every `TKCode.Arc*` package to `1.2.0`. The packages need Avalonia 12.1.6 or a later 12.x.
- `TKCode.Arc.Special` no longer brings StreamMark, Markdig or TextMate, and `TKCode.Arc.Blocks` no longer brings
  TextMate (since `1.2.0-preview.1`). An app that shows colored code in blocks or special components adds
  `TKCode.Arc.Highlighting` and calls `UseArcHighlighting()` inside `UseArc(...)`.

### Changed

- Avalonia 12.1.6 (was 12.1.5): the repository builds and tests against it, and the packages ask for
  `[12.1.6, 13.0.0)`. It brings browser clipboard and safe-area fixes and native resource leak fixes.

### Added

- **Ribbon** (new package `TKCode.Arc.Ribbon`, `UseArcRibbon()`; issue #166): `Ribbon` holds `RibbonTab`s, each tab
  holds `RibbonGroup`s, each group holds commands. `RibbonButton` lays out an icon and a label as `Large` (icon over
  label, the full height of the group), `Medium` (icon beside label, three to a column) or `Small` (icon alone);
  `RibbonToggleButton` stays on or off (`IsChecked`, `IsCheckedChanged`); `RibbonDropDownButton` opens a menu of Arc
  `MenuEntry` rows (inline, or `ItemsSource` / `ItemTemplate`); `RibbonSplitButton` runs its default action from the
  icon and opens its menu from the chevron part; `RibbonSeparator` starts a new column; any other control stacks like a
  medium command. Tooltips show the label with `Shortcut` and `Description`.
  - Adaptive groups: when the ribbon is narrower than its groups they shrink one step at a time (large to medium, then
    everything small, then the whole group collapses into a button that shows it in a drop-down). Each command stops
    at its `MinSize`; steps that would not save room are skipped; a higher `ReductionPriority` shrinks first and equal
    groups take turns from the right; `CanCollapse="False"` keeps a group expanded. The layout depends only on the width.
    Groups can show a launcher button (`IsLauncherVisible`, `LauncherClick`, `LauncherCommand`).
  - The ribbon: `SelectedIndex` / `SelectedTab` with `SelectionChanged`, an accent underline that glides between tabs,
    contextual tabs (`IsContextual`, hidden and shown with `IsVisible`), `LeftContent` / `RightContent` for a File menu or
    a search box, and `IsMinimized` (the end button, Ctrl+F1 or a double-click on a tab) to collapse it to its tab row;
    a tab then opens its groups in a pop-up until a command runs. `ItemInvoked` reports every command the user runs,
    with the menu row when it came from a menu.
  - `QuickAccessToolBar`: its own small commands (`Items`) and the ribbon commands pinned by their `QuickAccessKey`
    (`Keys`, an observable list to save and restore). Users pin and unpin commands from a command's context menu (also
    Shift+F10) or the toolbar's customize menu; a pinned copy runs the ribbon command and follows its icon and state.
    Place it in an `ArcWindow` title bar or above or below the ribbon, and link it with `Ribbon`.
  - Keyboard: the tab row is one tab stop (arrows, Home, End), ArrowDown enters the groups, arrows move between commands,
    Escape returns to the tab. Built-in text in en-US, zh-CN and zh-TW. AOT and trimming safe, no reflection.
  - Gallery: a new "Ribbon" group with seven examples.

## 1.2.0-preview.6 - 2026-11-19

This patch preview fixes a crash in `ModelViewer` when a model is replaced while the previous one is still loading.

### Fixed

- `ModelViewer` no longer throws `ObjectDisposedException` when a new `Source` or `Model` replaces a load that is still
  running. The finished load used to read the token of the source that the replacement had already disposed
  (`TKCode.Arc.Graphics3D.Controls`, preview).

## 1.2.0-preview.5 - 2026-11-19

This preview adds four components rebuilt after their Arc designs: `CodeMagicMove` (Special › Type), a code block that
animates between versions of a snippet; `CelebrateButton` and `FeedbackMorph` (Special › Loaders), a confetti success
button and a feedback button that morphs into a form; and the `CodeReview` block (Blocks › Developer), a pull request
review in one card.

### Added

- `CelebrateButton` (`TKCode.Arc.Special`, Special › Loaders): an accent capsule for milestones. A press runs
  `Action`; while its task runs a spinner and `PendingLabel` show, a success bursts confetti from the button's outline,
  kicks the button and turns the label into a check with `SuccessLabel` while the width springs to fit, and a failure
  shows `ErrorLabel` without a burst. Two-way `Status` (`CelebrateButtonStatus`) for driving it from outside,
  `StatusChanged` (`CelebrateButtonStatusChangedEventArgs`), `ResetAfter` (2.4 s), `Cooldown` (1.2 s),
  `ParticleCount` (44, at most 180 in the air), `ConfettiColors`, `Celebrate()` and `Reset()`. Reduced motion keeps
  only a crossfade of the label; the confetti loop stops when the last piece fades.
- `FeedbackMorph` (`TKCode.Arc.Special`, Special › Loaders): a feedback button that springs open into a small form (a question, five mood
  faces, a note and a send button) and folds into a thank-you pill, all in one shape
  ([ADR 0053](design/decisions/0053-code-and-feedback-design-reference.md),
  [spec](design/components/special/loaders/feedback-morph.md)). `SubmitHandler` receives a `FeedbackMorphSubmission`
  (mood and note); a failed send keeps the panel open with an error and the draft. `Side` and `Align` choose which way
  the panel grows, `Moods` replaces the scale (`FeedbackMood`, `FeedbackMoodCollection`, `FeedbackFace`), and
  `SelectedMood`, `Message` and `IsOpen` bind both ways, with `Submitted`, `StateChanged` and `SelectionChanged`.
- `CodeMagicMove` (`TKCode.Arc.Special`, Special › Type): a code block that moves between versions of a snippet. Words that stay glide to
  their new line and column, removed words fade and lift out, and new code types in behind an accent caret while the
  block follows the new line count. Changed lines carry a band with an accent rule, the header counts added and removed
  lines, and step dots, the arrow keys and a sideways drag (scrub, commit past a third or on a flick, otherwise rewind)
  walk through `Steps` (`CodeMagicMoveStep`: `Code`, `Title`, `Description`, `FileName`). `Value` / `ValueChanged`,
  `AutoPlay`, `Interval`, `Speed`, `IsPaused`, `Label` and `AccentBrush`; colors come from the highlighting package
  (`UseArcHighlighting()`, `Language`). Reduced motion changes steps at once and keeps autoplay off (ADR 0053).
- `CodeReview` (`TKCode.Arc.Blocks`, Blocks › Developer): a pull request review in one card. File
  tabs track open conversations and what was viewed, a syntax-colored unified diff takes a comment on any line (with an
  optional suggested change), threads fold to one line once resolved, suggestions are applied straight into the diff and
  Approve sends the review with its pending comments, then turns into Approved (Undo withdraws it). Data types
  `CodeReviewPullRequest`, `CodeReviewFile`, `CodeReviewDiffLine`, `CodeReviewThread`, `CodeReviewComment`,
  `CodeReviewSuggestion`, `CodeReviewPerson`, `CodeReviewSubmission` and `CodeReviewLabels`; events report every
  action. The diff is colored through the library's highlighting contract (install `UseArcHighlighting()`). Design
  reference: Arc Code review ([ADR 0053](design/decisions/0053-code-and-feedback-design-reference.md)).

## 1.2.0-preview.4 - 2026-11-19

This preview adds field label customization and fixes picker localization, Combobox pointer interaction, and
Drawer spacing. ArcGallery also applies the selected motion setting to demos that set their own motion level (#161).

### Added

- `Field.LabelFontWeight` sets the visible label's font weight on a field or on a container for its fields.
  Per-field values override the inherited setting, and unset labels use the theme weight (#163).

### Fixed

- Clicking the Combobox chevron toggles the list and focuses the search input on open (#163).
- DatePicker, Calendar, DateRangePicker and TimePicker use Arc language resources for their built-in text.
  Changing the language updates existing controls and leaves app-supplied text in place (#165).
- Drawer header and body spacing follows the narrow layout and its template margins can be overridden with styles (#164).

## 1.2.0-preview.3 - 2026-11-17

The third preview of 1.2 (1.2.0-preview.2 was never published) adds a 3D engine and its controls as four new preview packages that share the release version. Nothing changes in the other packages' API: they are republished at 1.2.0-preview.3 with the
Terminal build fix of [#162](https://github.com/AIDotNet/TKCode.Arc/issues/162). 

### Graphics3D (preview packages)

`TKCode.Arc.Graphics3D`, `TKCode.Arc.Graphics3D.WebGpu`, `TKCode.Arc.Graphics3D.Controls` and `TKCode.Arc.Graphics3D.Browser` are previews released with the other packages; their API may change between previews without a deprecation period.

- **`TKCode.Arc.Graphics3D` (new, preview)**: a 3D engine for .NET with no UI dependency, in the
  namespace `TKCode.Arc.Graphics3D` ([ADR 0051](design/decisions/0051-graphics3d-package.md),
  [architecture](design/architecture/graphics3d.md)). Scene graph (`Scene`, `Object3D`, `Mesh`, `InstancedMesh`,
  `SkinnedMesh`, `Line`, `Points`, `Sprite`), geometries and curves, node-based materials (`BasicMaterial`,
  `LambertMaterial`, `PhongMaterial`, `ToonMaterial`, `StandardMaterial`, `PhysicalMaterial`, `NodeMaterial`; graphs built
  with `Shading.Sl`), lights with shadow maps, image-based lighting from HDR panoramas, the glTF material layers (clear coat, sheen, specular, transmission and
  volume, iridescence, anisotropy), post-processing
  (ambient occlusion, depth of field, outlines, bloom, vignette, grading, FXAA, and full-screen passes of your own built
  from shader nodes: `PostPass`), tone mapping, fog, animation
  (`AnimationMixer`), glTF 2.0 loading (`GltfLoader`) with built-in PNG, JPEG, Radiance HDR and KTX2 (Basis Universal ETC1S and UASTC, decoded
  to RGBA) decoders, Draco and meshopt decompression in managed code (`DracoDecoder`, `MeshoptDecoder`, `Ktx2Decoder`) and animation of material, light
  and camera properties (`KHR_animation_pointer`), ray casting with a
  BVH (`Raycaster`), `OrbitControls`, helper objects, an optional render thread (`ThreadedGraphicsDevice`: the calling thread records each
  frame and a thread that owns the context plays it back), and a renderer over a WebGPU-shaped hardware interface with an OpenGL
  ES 3.0 / OpenGL 3.3 backend. It is not covered by the deprecation rule: its API may change
  between previews.
- **`TKCode.Arc.Graphics3D.WebGpu` (new, preview)**: `WgpuDevice`, a `GraphicsDevice` over
  [wgpu-native](https://github.com/gfx-rs/wgpu-native) (Metal, Vulkan, Direct3D 12), with compute shaders
  ([architecture, section 12](design/architecture/graphics3d.md)). The native library is not in the package: pass the
  path of `libwgpu_native` (v29) to `WgpuDevice.Create`. It draws the same pictures as the OpenGL device from the same
  shader text. Verified off-screen on macOS (Metal) and in a Linux container (Vulkan on Mesa's software rasterizer);
  in a window it shows through `Viewport3D.DeviceFactory` (read back into a bitmap), tried on macOS (Metal) and on
  Windows (Vulkan, an NVIDIA card). On wgpu's OpenGL ES backend multisampled targets and viewport changes inside a pass
  come out wrong, and Direct3D 12 has not been run.
- **`TKCode.Arc.Graphics3D` hardware interface, added for it**: `ShaderLanguage.Glsl450`, `BufferUsage.Storage`,
  `DeviceCapabilities.ComputeShaders` / `MaxComputeWorkGroupSize` / `MaxComputeWorkGroups` / `MaxStorageBuffers`,
  `GraphicsDevice.CreateComputeProgram` / `SetStorageBuffer` / `DispatchCompute` / `ReadBuffer` (they throw
  `NotSupportedException` on the OpenGL device, which has no compute stage), `GraphicsDevice.SupportsVertexFormat`, and
  `GpuCompute`, which runs a GLSL kernel over arrays on the GPU (buffers in, buffers out).
- **`TKCode.Arc.Graphics3D.Controls` (new, preview)**: `Viewport3D`, which draws a scene inside the
  Avalonia composition tree and renders on demand, and `ModelViewer`, which shows a glTF file or any object with studio
  lighting, a ground shadow, orbit controls, auto-rotation and a reset button; register them with `UseArcGraphics3D()`. On macOS it works under
  Avalonia's default Metal renderer (its own OpenGL context, pictures handed over as IOSurfaces); elsewhere it uses
  `OpenGlControlBase`. Where neither works (software rendering) it falls back to an off-screen context of its own and a
  bitmap; `Viewport3D.Presentation` says which way is in use. `UseRenderThread` moves the drawing to a render thread where the
  viewport owns its context, and `DeviceFactory` lets it draw with a device of the application's choice (the WebGPU
  backend, for example), read back into a bitmap. `ModelViewer`'s built-in text is in en-US, zh-CN and zh-TW, and its `Source` takes a file path, an `avares://`
  resource or an `http(s)://` address.
  Verified on macOS, on Windows (one machine with an NVIDIA card: ANGLE / Direct3D 11, the software mode, the driver's
  OpenGL through WGL, and WebGPU over Vulkan) and on Linux (X11 with Mesa's software OpenGL, in a container); real Linux
  GPU drivers, Wayland and other Windows graphics hardware are untested.
- **`TKCode.Arc.Graphics3D.Browser` (new, preview)**: `Viewport3D` and `ModelViewer` in the browser
  (WebAssembly). Avalonia.Browser shares neither its WebGL context nor textures and `OpenGlControlBase` never starts
  there, so the viewport draws in a WebGL 2 context of its own on a canvas that is never shown, and presents the picture
  as a bitmap (`Viewport3D.Presentation` reads `Bitmap`): one read-back per drawn frame. A browser app references the
  package and adds `UseArcGraphics3DBrowser()` to `UseArc(...)`; its project file needs nothing else. Without the
  package `RendererError` says what is missing. Verified in headless Chromium with software WebGL only; real graphics
  hardware, Firefox and Safari are untested.
- `TKCode.Arc.Graphics3D`: the OpenGL backend declares a delegate for every native signature shape it calls
  (`GlSignatures`), which the WebAssembly build needs to make its interpreter-to-native trampolines; without them the
  first `glClearColor` ends the program in the browser. `GlDevice` reports ETC2, S3TC and ASTC support from WebGL's own
  extension names under WebGL 2 (ETC2 is not mandatory there).

## 1.2.0-preview.1 - 2026-11-17

The first preview of 1.2: the fixes from the architecture review
([#157](https://github.com/AIDotNet/TKCode.Arc/issues/157)) and a richer `TerminalView`.

- **Terminal.** `TerminalView` draws the rest of what the terminal core already captures: bold and italic faces, every
  underline style, grapheme clusters and emoji, box drawing and Powerline glyphs, and a blinking cursor
  ([#139](https://github.com/AIDotNet/TKCode.Arc/issues/139)–[#143](https://github.com/AIDotNet/TKCode.Arc/issues/143)).
  Hosts can add their own drawing and glyphs.
- **Dependencies.** `TKCode.Arc.Special` no longer pulls in StreamMark, Markdig or TextMate, and `TKCode.Arc.Blocks` no
  longer pulls in TextMate. Call `UseArcHighlighting()` yourself to keep colored code.
- **Backends.** The audio, video and PDF backends can be enabled from `UseArc(...)`, and controls follow a backend
  that arrives late, as a browser's `UseAsync()` can.
- **New helpers.** Fonts can be registered from `UseArc(...)`; Core adds `ArcColor` and `ArcFormatting.Bytes`.
- **Public API is tracked.** Every package's public API is now listed in `PublicAPI.Shipped.txt` /
  `PublicAPI.Unshipped.txt` and checked at build time.

Nothing is removed and no signature changes. Some defaults do change:
- `UseArcSpecial()` / `UseArcBlocks()` no longer enable highlighting;
- `TerminalView` looks different, and its default font starts with Geist Mono.

See Changed for both. Install it with `--version 1.2.0-preview.1` (or `--prerelease`).

### Added

- `ArcColor` (Core: `Lerp`, `LerpOklab`, `WithOpacity`) and `ArcFormatting.Bytes` ("512 B", "19 KB", "2.4 MB",
  "1.5 GB"). These are the shared helpers that controls used to write for themselves
  ([#148](https://github.com/AIDotNet/TKCode.Arc/issues/148)). The activity components' byte sizes now come from
  `ArcFormatting.Bytes`, which also shows gigabytes; before, sizes over 1 GB read in MB.
- `UseArcFonts()` and `UseArcPixelFonts()` (TKCode.Arc.Fonts) register Geist, Geist Mono and the pixel fonts from
  `UseArc(...)`, the same as `WithArcFonts()` / `WithArcPixelFonts()`; calling both is harmless. TKCode.Arc.Fonts now
  references TKCode.Arc.Foundation ([#151](https://github.com/AIDotNet/TKCode.Arc/issues/151)).
- **Backends follow late arrivals** ([#149](https://github.com/AIDotNet/TKCode.Arc/issues/149)):
  - `ArcAudio.BackendChanged` and `ArcPdf.BackendChanged` join `ArcVideo.BackendChanged`. All three are raised once per
    change, and setting the same backend again raises nothing.
  - `VideoPlayer` and `MediaPlayer` replace their player when the process backend changes, for example when a browser's
    `UseAsync()` finishes after they were created. `MediaPlayer` does so only when its `AudioBackend` is not set.
  - `PdfViewer` and the attached `Pdf.Source` open the source again when it failed with `BackendUnavailable`.
- **`UseArc(...)` entries for the platform backends** ([#149](https://github.com/AIDotNet/TKCode.Arc/issues/149),
  [#151](https://github.com/AIDotNet/TKCode.Arc/issues/151)):
  - `UseArcAudioNative()`, `UseArcAudioBrowser()`, `UseArcVideoNative()`, `UseArcVideoBrowser()`, `UseArcPdfNative()`
    and `UseArcPdfBrowser(assetsUrl)` enable the backend when the app starts and show up in `ArcRuntime.Packages`.
  - The Video and Pdf ones also enable `UseArcVideo()` / `UseArcPdf()`.
  - The browser ones start loading without waiting; the controls move over when the backend arrives.
  - The static `Use()` / `UseAsync()` methods stay as they are.
  - `TKCode.Arc.Audio.Native` and `TKCode.Arc.Audio.Browser` now reference `TKCode.Arc.Foundation` for this.
- **`TKCode.Arc.Terminal`, text** ([#139](https://github.com/AIDotNet/TKCode.Arc/issues/139)): SGR 1 and 3 draw with the
  family's bold, italic and bold-italic faces, or synthesized ones when it has none; a fallback font is asked for the
  same style. New `TerminalView` properties: `FontWeight`, `BoldFontWeight` (default `Bold`; below `SemiBold` it is not
  emboldened), `LineHeight` (default 1), `BoldIsBright` (default `false`) and `TextBlink` (default `true`: SGR 5 and 6
  text blinks while it is on screen).
- **`TKCode.Arc.Terminal`, decorations** ([#140](https://github.com/AIDotNet/TKCode.Arc/issues/140)): single, double,
  curly, dotted and dashed underlines in the SGR 58 color or the foreground, strikethrough and overline. `CellMetrics`
  gains `UnderlinePosition`, `StrikethroughPosition`, `StrikethroughThickness` and `BoxThickness`, as init-only
  properties, so its constructor is unchanged. `TerminalView.HoveredLink` and `LinkForeground` underline the link under
  the pointer, with a double line where the text is already underlined.
- **`TKCode.Arc.Terminal`, clusters** ([#141](https://github.com/AIDotNet/TKCode.Arc/issues/141)): combining marks, ZWJ
  sequences, flags, skin tones and keycaps are shaped with HarfBuzz and stay on the grid. VS15 and VS16 pick text or
  emoji presentation. Emoji are drawn from the platform's color emoji font, or from `EmojiFontFamily`, and scaled to fit
  their cells. ASCII text is not shaped.
- **`TKCode.Arc.Terminal`, custom glyphs** ([#142](https://github.com/AIDotNet/TKCode.Arc/issues/142)): box drawing,
  block elements, shades, braille and Powerline separators are drawn by the view in whole device pixels, so lines meet
  across cells with any font. `CustomGlyphs` (default `true`) switches this off. `TerminalBuiltInGlyphs` is public.
- **`TKCode.Arc.Terminal`, cursor and contrast** ([#143](https://github.com/AIDotNet/TKCode.Arc/issues/143)):
  - `CursorBlink` (`Program` by default: the cursor blinks when the program asks) and `CursorBlinkInterval` (600 ms).
    The cursor blinks only while the view has focus, and typing or new output shows it again.
  - `UnfocusedCursorStyle` (`Hollow`, `None` or `Same`) and `CursorBarWidth` (in DIP).
  - `CursorTextColor`, and a cursor that would disappear on the cell's background takes the cell's foreground.
  - A cursor on a wide character covers both of its cells.
  - `MinimumContrastRatio` (default 1, which turns it off; VS Code uses 4.5) adjusts text that falls below the ratio.
    Box drawing, block, braille, Powerline, emoji and invisible cells are left alone.
- **`TKCode.Arc.Terminal`, extension points**:
  - `TerminalView.Layers` takes `ITerminalRenderLayer`s, drawn below the text, above it, or above the cursor
    (`TerminalLayerPlacement`). Use them for selection, search highlights or command marks. They get a
    `TerminalRenderContext` that gives cell bounds and the colors the view uses for each cell.
  - `TerminalView.GlyphProviders` takes `ITerminalGlyphProvider`s, which draw code points of your choice (icon sets, more
    symbol ranges) as `TerminalGlyph` shapes, ahead of the built-in glyphs.
  - `TerminalView.CellBounds` and `CellAt` convert between cells and DIP coordinates.
  - `TerminalColorMath` has the WCAG luminance and contrast math, mixing, and the contrast adjustment.

### Changed

- `TerminalView` faint text (SGR 2) is now mixed halfway towards the cell's background. It used to be darkened, which
  made it darker than normal text on light themes.
- `TerminalView` defaults that change how a terminal looks. To get the earlier look back:
  - set `UnfocusedCursorStyle="Same"` to stop drawing a hollow cursor while the view does not have focus;
  - set `CursorBlink="Never"` and `TextBlink="False"` to stop blinking;
  - set `CustomGlyphs="False"` to take box drawing and block characters from the font again.
- `TerminalView`'s default `FontFamily` starts with Geist Mono (`fonts:GeistMono#Geist Mono`), Arc's code font, when the
  app registers it with `WithArcFonts()` or `UseArcFonts()`; otherwise it is the same list as before
  ([#150](https://github.com/AIDotNet/TKCode.Arc/issues/150)). Set `FontFamily` to keep the old look.
- `ArcPdfNative.Use()` no longer waits for PDFium to start while it holds its lock. A second caller waits for the same
  start, and the three native packages share one way of finding their library under `runtimes/<rid>/native`
  ([#149](https://github.com/AIDotNet/TKCode.Arc/issues/149)).
- **Dependencies** ([#147](https://github.com/AIDotNet/TKCode.Arc/issues/147)): `TKCode.Arc.Special` no longer depends
  on `TKCode.Arc.Markdown` or `TKCode.Arc.Highlighting`, and `TKCode.Arc.Blocks` no longer depends on
  `TKCode.Arc.Highlighting`. An app that uses Special no longer carries StreamMark, Markdig or TextMate; one that uses
  Blocks no longer carries TextMate. The Special components that show code (AskYourData, CodeSuggestion, DesignToCode,
  InstallSnippet) and the AI and support blocks color it through the same highlighter as `CodeBlock`, which
  `UseArcHighlighting()` installs. **To keep colored code**, add `TKCode.Arc.Highlighting` and call
  `UseArcHighlighting()` in `UseArc(...)`: `UseArcSpecial()` and `UseArcBlocks()` no longer enable it, and without it
  that code is plain text. `UseArcBlocks()` still enables `UseArcMarkdown()`.

## 1.1.1 - 2026-11-17

The stable release of everything shipped in `1.1.1-preview.1` to `1.1.1-preview.5`, plus one change that ships here
for the first time: Markdown and code highlighting leave the main package
([#132](https://github.com/AIDotNet/TKCode.Arc/issues/132), ADR 0050). `TKCode.Arc` no longer depends on StreamMark,
Markdig, TextMateSharp, its grammars or the native Oniguruma library, which made up about 8.5 MiB of a trimmed app that
used none of them. **This is a breaking change inside 1.x**, made on purpose (see Upgrading from 1.1.0); apart from it
nothing is removed, and the members that no longer apply stay as `[Obsolete]` (see Deprecated). The previews also bring
`MonthCalendar`, `SlideToConfirm`, `WindowRange` and `CursorTrailDraw`, left-hand field labels, a long-press edit menu
for Arc Mobile text fields, `TerminalView` on iOS and Android, and rebuilt `KeycapKeyboard`, `PrizeWheel`,
`BranchGraph`, `SandText`, `SplitBar` and `TocProgress`. Install it without `--prerelease`. The notes of each preview,
with every detail and issue link, follow below.

### Upgrading from 1.1.0

- **Markdown and highlighting (breaking)**: `Markdown`, `MarkdownHighlightPlugin`, `ChatThread` and `ChatComposer` (and
  their tokens) moved to the new `TKCode.Arc.Markdown` assembly. Their names, the `TKCode.Arc` namespace, the `arc:` XAML
  namespace, properties, events and token names are unchanged, but code built against an earlier `TKCode.Arc` has to be
  rebuilt. Without `UseArcHighlighting()`, `CodeBlock`, the `RichTextEditor` code blocks and Markdown's fenced code show
  plain text.
  - An app that uses `Markdown`, `ChatThread` or `ChatComposer`: add `TKCode.Arc.Markdown` and call `UseArcMarkdown()`.
  - An app that wants colored code in `CodeBlock`, the rich text editor or Markdown: add `TKCode.Arc.Highlighting` and
    call `UseArcHighlighting()`.
  - An app that uses `TKCode.Arc.Blocks`, `TKCode.Arc.Special` or `TKCode.Arc.A2UI` needs no change: these packages
    depend on both new packages, and `UseArcBlocks()`, `UseArcSpecial()` and `UseArcA2UI()` enable them.

  ```csharp
  AppBuilder.Configure<App>()
      .UsePlatformDetect()
      .UseArc(arc => arc.UseArcControls()
                        .UseArcMarkdown()        // Markdown, ChatThread, ChatComposer
                        .UseArcHighlighting());  // colored code
  ```

- **Packages**: `TKCode.Arc.Markdown` and `TKCode.Arc.Highlighting` are new on NuGet. All packages
  are still released on one version; keep them on the same one.
- **Blocks catalog**: the groups follow uiarc.dev's. There is a new Agents group, and the whole-page blocks moved to the
  Screens groups (`BlockCatalog.ScreenGroups`), so code that filters `BlockCatalog.Blocks` by a group code may need the
  new codes. Class names, namespaces and packages are unchanged.
- **Look and behavior changes you may notice**: `KeycapKeyboard` is a typing board with a text area (`ShowsText="False"`
  hides it); `PrizeWheel` shows a reward panel (`IsPanelVisible="False"` for the wheel alone) and spins by flick or hold
  instead of a click on its face; `BranchGraph` is a merge strategy preview; `SandText` is a falling-sand headline that
  fills its width; `SplitBar` and `TocProgress` follow their Arc designs (`TocProgress` shows the minutes left;
  `ShowsTimeLeft="False"` brings the percentage back).
- **Arc Mobile languages**: `TKCode.Arc.Mobile` now has a language catalog (`TextEditMenuLangResourceKind`, en-US, zh-CN,
  zh-TW). An app that enables `UseArcMobile()` and lists another language in `UseLanguages` gets the startup error that
  lists missing text; keep to those three languages until the package ships that language.
- **Deprecated members** keep working; move to the new names when convenient (see Deprecated).

### Added

- **`TKCode.Arc.Markdown`** (new package): `Markdown`, `MarkdownHighlightPlugin`, `ChatThread` and `ChatComposer`, moved
  here from `TKCode.Arc` with their tokens and themes. Register with `UseArcMarkdown()`. It depends on StreamMark, not
  on TextMate.
- **`TKCode.Arc.Highlighting`** (new package): the TextMate highlighting of `CodeBlock`, the `RichTextEditor` code
  blocks and Markdown's fenced code, in Arc's role palette as before. Register with `UseArcHighlighting()`. The MSBuild
  property `ArcHighlightLanguages` keeps only the grammars a trimmed publish lists, for example
  `<ArcHighlightLanguages>csharp;json;xml</ArcHighlightLanguages>`; an unknown name warns (ARCH001). With `csharp;json`
  the grammars assembly goes from 6.7 MB to 0.7 MB. It applies wherever ILLink trims (PublishTrimmed, WebAssembly), not
  to Native AOT.
- **`TKCode.Arc`**: `LabelPlacement` and `LabelWidth` on the standalone fields, and the inherited attached properties
  `Field.LabelPlacement` / `Field.LabelWidth`, put the label in a column left of the frame
  ([#131](https://github.com/AIDotNet/TKCode.Arc/issues/131)); `UnavailableCaptionButtons="Hide"` on `ArcWindow`,
  `TitleBar` and `WindowCaptionButtons` hides the caption buttons a window cannot use
  ([#130](https://github.com/AIDotNet/TKCode.Arc/issues/130)), and `TitleBar` gains `ShowMinimizeButton`,
  `ShowMaximizeButton` and `ShowCloseButton`; `UserMenu.StatusLabel`, `ThemeLabel`, `SignOutLabel` and `SigningOutLabel`;
  `ColorPicker.TriggerChipPart`, `TriggerNamePart` and `TriggerHexPart`.
- **`TKCode.Arc.Blocks`**: `MonthCalendar` (Screens › Calendars), a calendar app screen around a month;
  `BlockCatalog.ScreenGroups` and the `Agents` group.
- **`TKCode.Arc.Special`**: `SlideToConfirm` (Loaders), a slider you drag to the end to confirm an action; `WindowRange`
  (Sliders), a movable window over a live area chart; `CursorTrailDraw` (Cursor), a sketching whiteboard; the new members
  of the rebuilt `KeycapKeyboard`, `PrizeWheel`, `BranchGraph`, `SandText`, `SplitBar` and `TocProgress`.
- **`TKCode.Arc.Mobile`**: `TextEditMenu`, the long-press edit menu (Cut, Copy, Paste, Select All) of `TextField`,
  `Searchbar` and any `TextBox` ([#137](https://github.com/AIDotNet/TKCode.Arc/issues/137)).
- **`TKCode.Arc.Terminal`**: libghostty-vt for Android (arm64, x64, arm; API 29 and later) and iOS, so `TerminalView`
  runs on phones, with or without NativeAOT ([#136](https://github.com/AIDotNet/TKCode.Arc/issues/136)).
- **Gallery** ([AIDotNet/ArcGallery](https://github.com/AIDotNet/ArcGallery)): docs and demos for every new component in
  English, 简体中文 and 繁體中文.

### Changed

- **Breaking:** `Markdown`, `MarkdownToken`, `MarkdownHighlightPlugin`, `ChatThread`, `ChatThreadToken`,
  `ChatComposer` and `ChatComposerToken` are in the `TKCode.Arc.Markdown` assembly, and highlighting needs
  `TKCode.Arc.Highlighting` (see Upgrading from 1.1.0). A highlighter that is enabled after a `CodeBlock` was created
  colors it on its next change.
- `TKCode.Arc.Blocks`, `TKCode.Arc.Special` and `TKCode.Arc.A2UI` depend on both new packages, so they look and behave
  as before.
- `KeycapKeyboard`, `PrizeWheel`, `BranchGraph`, `SandText`, `SplitBar` and `TocProgress` were rebuilt after their Arc
  designs; the Blocks catalog groups and source folders follow uiarc.dev's sidebar (details in `1.1.1-preview.1`).

### Fixed

- `TextField` and `Searchbar` (`TKCode.Arc.Mobile`) had no long-press menu, so on a phone there was no way to paste
  into them ([#137](https://github.com/AIDotNet/TKCode.Arc/issues/137)).
- `TerminalView` on Android: the default font list falls through to monospace, and the cell metrics follow the screen's
  scaling ([#136](https://github.com/AIDotNet/TKCode.Arc/issues/136)).
- `DataGrid`: the filter row's gutter follows a light/dark switch at run time
  ([#135](https://github.com/AIDotNet/TKCode.Arc/issues/135)).
- `ExpandableCard` no longer cuts its shadow off at the card's edge
  ([#129](https://github.com/AIDotNet/TKCode.Arc/issues/129)).
- `UserMenu` follows the app's language ([#123](https://github.com/AIDotNet/TKCode.Arc/issues/123)).
- `ColorPicker`: an empty label no longer reserves a blank line, and the morphing header folds back onto the actual
  trigger.
- Video on Android (`TKCode.Arc.Video.Native`): a Java exception from the platform puts the player in `Failed` instead of
  closing the app.
- Charts: a `LineChart` narrower than its tooltip no longer throws; `DonutChart` and `BarChart` in a `Card` no longer
  clip their large numbers.

### Deprecated

Nothing is removed. Each of these keeps working, is marked `[Obsolete]` and stays for at least two stable releases; it can
only be deleted in a new major version.

- **`SandText.Trigger`**: use `IsDigEnabled`.
- **`SandText.Drift`, `Duration`, `Distance` and `MaxGrains`**: no longer change anything; use `DigRadius` and
  `GrainSize`.
- **`BranchGraph.IsNewestFirst`**: no longer has an effect, the newest commit is always on top. Remove it.
- **`BranchGraphLabels.Ready`, `Drawing`, `Paused`, `Done`, `Speed`, `ReadyCaption`, `FirstCaption`, `CommitCaption`,
  `BranchCaption`, `MergeCaption`, `TagCaption` and `DoneCaption`**: no longer shown; use `BeforeSummary`,
  `MergeSummary`, `RebaseSummary` and `SquashSummary`.

### Known limitations

- `TKCode.Arc.Mobile.iOS` (the iOS edit actions for Avalonia text boxes) is not on NuGet yet, because CI does not pack
  iOS projects; reference the project for now.

## 1.1.1-preview.5 - 2026-11-16

Mobile text fields get a long-press edit menu: `TextField` and `Searchbar` (`TKCode.Arc.Mobile`) now offer Cut, Copy,
Paste and Select All, so text can be pasted on a phone ([#137](https://github.com/AIDotNet/TKCode.Arc/issues/137)).
`TKCode.Arc.Terminal` now runs on iOS and Android ([#136](https://github.com/AIDotNet/TKCode.Arc/issues/136)). Nothing is
removed and the API of existing members is unchanged. Install it with `--version 1.1.1-preview.5` (or `--prerelease`).

### Added

- `TextEditMenu` (`TKCode.Arc.Mobile`): the long-press edit menu of a text field, a row of Cut, Copy, Paste and Select
  All above the text ([#137](https://github.com/AIDotNet/TKCode.Arc/issues/137)). It derives from Avalonia's
  `PopupFlyoutBase`, so set it as the `ContextFlyout` of any `TextBox` to give it the menu. It shows only the actions
  that apply (no Cut or Copy without a selection or in a password box, no Cut or Paste when read only, no Select All
  once all is selected), opens without taking focus so the soft keyboard stays up, and closes on a tap outside, on
  typing and when the field loses focus. Its text comes from the new `TextEditMenuLangResourceKind` catalog (en-US,
  zh-CN, zh-TW), and its geometry from `TextEditMenuToken`. `TextEditMenu.Platform` (an `ITextEditMenuPlatform`) lets a
  platform package show the system's own edit menu in its place.
- `TKCode.Arc.Terminal` carries libghostty-vt for Android (arm64, x64, arm; API 29 and later) and iOS (a dynamic
  `ghostty-vt.xcframework` for devices and the simulator), so `TerminalView` runs on phones, with or without NativeAOT
  ([#136](https://github.com/AIDotNet/TKCode.Arc/issues/136)). No build targets are needed: NuGet picks
  `runtimes/android-*` for the Android RIDs, and the iOS SDK embeds the xcframework from the package.
- `TKCode.Arc.Mobile.iOS` (new project, `net10.0-ios` and `net11.0-ios`; not on NuGet in this preview, because CI does
  not pack iOS projects yet: reference the project for now): the iOS edit actions for Avalonia text boxes
  ([#137](https://github.com/AIDotNet/TKCode.Arc/issues/137)). Avalonia.iOS 12.1.5 does not implement `cut:`, `copy:`,
  `paste:` and `selectAll:`, so the keyboard's "Paste from …" suggestion did nothing. Derive the app delegate from
  `ArcAppDelegate<App>` (in place of `AvaloniaAppDelegate<App>`) and those actions reach the focused `TextBox`, the
  suggestion pastes, and on iOS 16 and later a long press on a `TextField` opens the system edit menu above the text.
  Paste reads the pasteboard inside the system's paste action, so iOS does not ask "Allow Paste?". An app that keeps
  its own delegate base forwards to `ArcIosTextEditing`. Android needs no package: Avalonia.Android already handles the
  keyboard's paste, and the Arc menu shows there.

### Fixed

- `TextField` and `Searchbar` (`TKCode.Arc.Mobile`) had no long-press menu, so on a phone there was no way to paste
  into them ([#137](https://github.com/AIDotNet/TKCode.Arc/issues/137)). Avalonia's `TextBox` shows its `ContextFlyout`
  on a long press and from the selection handles, but the theme set none. It now sets a `TextEditMenu`; a long press
  opens it above the field at the finger, also in a field nobody has typed in yet. A `ContextFlyout` or `ContextMenu`
  you set on the field still replaces it.
- `TerminalView` on Android: an unknown font family resolved to Roboto instead of a miss, so the default family list
  stopped at "Menlo"; a substituted face now counts as a miss and the list falls through to monospace. Cell metrics are
  recomputed on attach and when the scaling changes (phones report it after the first measure, which left the grid at
  1x) ([#136](https://github.com/AIDotNet/TKCode.Arc/issues/136)).

### Migration

- `TKCode.Arc.Mobile` now has a language catalog, `TextEditMenuLangResourceKind`, with en-US, zh-CN and zh-TW text. An
  app that enables `UseArcMobile()` and lists another language in `UseLanguages` gets the startup error that lists
  missing text, as it already does with the catalogs of the other Arc packages; keep to those three languages until the
  package ships that language.

## 1.1.1-preview.4 - 2026-11-16

Standalone Arc fields can put their label on the left: `LabelPlacement="Left"` and `LabelWidth` on the field, or
`arc:Field.LabelPlacement` / `arc:Field.LabelWidth` on a container ([#131](https://github.com/AIDotNet/TKCode.Arc/issues/131)).
Nothing is removed and the default (label on top) is unchanged. Install it with `--version 1.1.1-preview.4` (or `--prerelease`).

### Added

- `Field.LabelPlacement` and `Field.LabelWidth` (`TKCode.Arc`): inherited attached properties, also exposed as
  `LabelPlacement` / `LabelWidth` on `Field`, `Input`, `Textarea`, `PasswordField`, `PasswordStrength`, `SearchField`,
  `NumberField`, `MoneyInput`, `PhoneInput`, the pickers (`DatePicker`, `DateRangePicker`, `TimePicker`), `TagInput`,
  `Select`, `Combobox`, `MultiSelect`, `TreeSelect`, `Cascader` and `MorphSelect` ([#131](https://github.com/AIDotNet/TKCode.Arc/issues/131)).
  With `Left`, the label sits in a column left of the frame, vertically centred on the frame height of the field's `Size`
  (36, 44 or 50 px), and the description and error rows stay under the frame. `LabelWidth` fixes the column; `NaN`
  (the default) gives every field under the element that sets the placement (or the width, or `Grid.IsSharedSizeScope`)
  one column as wide as its widest label, capped at 240 px (`Form`'s `AutoLabelMaxWidth`), after which labels wrap.
  A field inside a `FormItem` keeps leaving its label to the item, and `FormItem` now also follows an inherited
  `Field.LabelPlacement="Left"`. A field inside another control's template ignores an inherited value, and the
  `ColorPicker` keeps its label on top.

## 1.1.1-preview.3 - 2026-11-16

A fix for `DataGrid` (`TKCode.Arc.AdvancedCharts`): the filter row's gutter now follows a light/dark switch at run time
([#135](https://github.com/AIDotNet/TKCode.Arc/issues/135)). Nothing is added or removed and the API is unchanged.
Install it with `--version 1.1.1-preview.3` (or `--prerelease`).

### Fixed

- `DataGrid`: the gutter cell of the filter row (below the select-all box, where the clear-filters button sits) kept the
  previous theme's surface after a light/dark switch at run time while no filter was active ([#135](https://github.com/AIDotNet/TKCode.Arc/issues/135)).
  The gutter paints its own background, and with the clear button hidden nothing asked it to repaint. A palette change
  now repaints it, and the header, filter and totals rows repaint their own surface as well.

## 1.1.1-preview.2 - 2026-11-15

New component: `SlideToConfirm` (`TKCode.Arc.Special`, Special › Loaders), a slider you drag to the end to confirm an action.
`ArcWindow`, `TitleBar` and `WindowCaptionButtons` can hide the caption buttons a window cannot use with
`UnavailableCaptionButtons="Hide"` ([#130](https://github.com/AIDotNet/TKCode.Arc/issues/130)), and `ExpandableCard` no longer
cuts its shadow off at the card's edge ([#129](https://github.com/AIDotNet/TKCode.Arc/issues/129)). Nothing is removed and
the default behavior of existing controls is unchanged. Install it with `--version 1.1.1-preview.2` (or `--prerelease`).

### Added

- `SlideToConfirm` (TKCode.Arc.Special, gallery: Special › Loaders): a slider you drag to the end to confirm an action.
  A liquid fill trails the thumb and necks down when the thumb pulls ahead, the track swells around the pressed thumb,
  an early release springs back, and a confirm draws the track into the thumb, shows a spinner while `ConfirmAction`
  runs and turns the arrow into a check. `Label`, `PendingLabel`, `ConfirmedLabel`, `ErrorLabel`, `ConfirmAction`,
  `Threshold` (0.9), `ResetAfter`, `IsHintEnabled`, `AccentBrush`, read-only `State` (`SlideToConfirmState`) and
  `Progress`; events `Confirmed` and `StateChanged` (`SlideToConfirmStateChangedEventArgs`); `Confirm()` and `Reset()`.
  Arrow, Page, Home and End keys move the thumb, holding Space or Enter glides it to the end. The track is 56 px tall
  below 360 px of width and 64 px from there.
- `UnavailableCaptionButtons` (`UnavailableCaptionButtonMode`: `Disable`, `Hide`) on `ArcWindow`, `TitleBar` and
  `WindowCaptionButtons` (issue #130): `Hide` hides minimize while `CanMinimize` is false and maximize while `CanResize`
  or `CanMaximize` is false, instead of disabling them. `Disable` (the default) keeps today's behavior. The property is
  inherited, so `UnavailableCaptionButtons="Hide"` on the window reaches its title bar; the macOS traffic lights stay
  the system's. `TitleBar` also gains `ShowMinimizeButton`, `ShowMaximizeButton` and `ShowCloseButton`.

### Fixed

- `ExpandableCard` no longer cuts its shadow off at the card's edge ([#129](https://github.com/AIDotNet/TKCode.Arc/issues/129)): the clip that keeps the header and details
  inside the rounded corners sat on the border that draws the shadow, which left straight vertical edges beside the
  corners. The clip now sits on an inner border.

## 1.1.1-preview.1 - 2026-11-14

New components: `MonthCalendar` (`TKCode.Arc.Blocks`, Screens › Calendars), a calendar app screen around a month, and
`WindowRange` and `CursorTrailDraw` (`TKCode.Arc.Special`). `KeycapKeyboard` becomes a typing board, and `PrizeWheel`,
`BranchGraph`, `SandText`, `SplitBar` and `TocProgress` are rebuilt after their Arc designs (see Changed for what looks
and behaves differently). The Blocks catalog follows uiarc.dev's groups: a new Agents group, and the whole-page blocks
move to the new Screens groups (`BlockCatalog.ScreenGroups`), so code that filters `BlockCatalog.Blocks` by a group code
may need the new codes. `UserMenu` follows the app's language ([#123](https://github.com/AIDotNet/TKCode.Arc/issues/123)),
and `ColorPicker`'s header folds back onto its trigger. Nothing is removed: members that no longer apply stay as
`[Obsolete]` (see Deprecated). Install it with `--version 1.1.1-preview.1` (or `--prerelease`).

### Added

- `ColorPicker`: `TriggerChipPart`, `TriggerNamePart` and `TriggerHexPart` name the trigger's chip, label and hex
  (declared with `[TemplatePart]`); a custom template keeps these names for the popup header to fold onto them.
- `UserMenu.StatusLabel`, `ThemeLabel`, `SignOutLabel` and `SigningOutLabel`: replace the text of the Status, Theme and
  Sign out rows (and the text shown while signing out) with the app's own. `null` (the default) uses the localized text.
- `KeycapKeyboard` is now a typing board: sculpted keycaps (housing, cap and
  dished face) scaled from one key unit, an accent Return or space bar, a glow under pressed keys and the typed text
  above the board. New members: `Value` (two-way) and `ValueChanged`, `Layout` (`KeycapLayout.Compact` or `Letters`),
  `Rows` with the new `KeycapRow` item class (custom rows such as a macro pad), `MaxLength` (280), `Placeholder`,
  `ShowsText` and `Clear()`. Every key is a tab stop and an accessibility button; the text area is a read-only text box.
- `PrizeWheel` (Special): the reward panel and gestures of a promo wheel. New properties `IsPanelVisible`,
  `IsOddsVisible`, `IsSingleSpin`, `DriftSpeed`, `IsDriftPaused`, `AccentBrush`, `WinnerPicker`, `Title`,
  `Description`, `HintText`, `WeakHintText`, `SpinAgainText`, `ClaimedText`, `CopyText`, `CopiedText`,
  `CopyFailedText`, `OddsTitle`, `SpinningText`, `WonAnnouncement` and `CodeAnnouncement`; events `SelectionChanged`
  (`PrizeWheelSelectionChangedEventArgs`, raised when `Result` changes) and `CodeCopied`; pseudo-classes `:charging`,
  `:won` and `:claimed`. `PrizeWheelSegment` gains `Detail`, `Code` and `IsFeatured`.
- `BranchGraph`: `SelectedStrategy` (`BranchGraphStrategy`: `Before`, `Merge`, `Rebase`, `Squash`) and `SelectionChanged`
  (`BranchGraphSelectionChangedEventArgs` with `OldValue`, `NewValue`, `IsUserChange`); `PullRequestTitle`,
  `PullRequestNumber`, `SourceBranch` and `TargetBranch`. `BranchGraphCommit`: `Hash`, `Body`, `AuthorAvatar`,
  `AuthorColor`, `Date`, `Additions`, `Deletions` and `Files`. `BranchGraphLabels`: the strategy names, the summaries, the
  merge and squash messages and the accessible names.
- `BlockCatalog.ScreenGroups`: the Screens groups (Dashboards, Projects, Calendars, People and customers, Inbox and
  support, Commerce), listed after the Blocks groups as on uiarc.dev. Blocks filed under them have their `Group` set to a
  screen group code (`Dashboards`, `ScreenProjects`, `Calendars`, `PeopleCustomers`, `InboxSupport`, `ScreenCommerce`).
- `BlockCatalog.Groups` has a new `Agents` group.
- `WindowRange` (TKCode.Arc.Special, gallery: Components › Sliders): a movable window over a live area chart. Drag its
  edges to resize it, drag or flick it to pan with momentum, or press elsewhere on the chart to glide it there; the start,
  length and end readouts roll to their new values, new `Data` morphs the chart, and `IsLive` pulses a dot on the latest
  point. `Start` / `End`, `SetRange`, `ValueChanged`, `ValueCommitted`, `MinSpan` / `MaxSpan`, `ValueFormatter`,
  `SpanFormatter`, `Ticks` (`WindowRangeTick`) and three keyboard sliders (start edge, window, end edge).
- **`SandText.DigRadius`, `IsDigEnabled`, `Palette`, `HeadingLevel` and `FontSizeRatio`** (`TKCode.Arc.Special`): how far
  the pointer digs (14 px), whether it digs, the grain colors (default: the text color, now the accent), the heading level
  reported to assistive technology (2) and a font size that follows the control's width.
- `CursorTrailDraw` (Special › Cursor, `TKCode.Arc.Special`): a sketching whiteboard. Ink follows the pointer with
  smoothing and takes its width from pen pressure or speed, tapering at both ends; the laser pointer leaves a trail that
  fades on its own; rough circles, ellipses, boxes, squares, triangles, four sided shapes and lines snap to clean shapes
  on a spring when the pen lifts, with a chip to keep them as drawn. Items are reported in board units (1000 wide)
  through `ItemsChanged` and load back with `SetItems`. New types: `CursorTrailDrawInk`, `CursorTrailDrawItem`,
  `CursorTrailDrawTool`, `CursorTrailDrawShape`, `CursorTrailDrawChange`, `CursorTrailDrawItemsChangedEventArgs`.
- `MonthCalendar` (TKCode.Arc.Blocks, Screens › Calendars): a calendar app screen around a month. A month grid packs
  all-day and multi-day bars and timed chips into lanes with "N more", a docked day panel (resizable 300–460, a sheet
  below 1080) shows busy time, the schedule, free gaps to block as focus time, event details with replies, guests, notes,
  a link to copy and a calendar picker, and a new event form; chips drag to another day, dragging across days plans a
  span, moves and deletes undo from a toast; a sidebar (a sheet below 900) has Calendar, Upcoming, Invitations, calendar
  toggles with Only and All, teammates' months and an account menu (week start, weekends); narrower than 560 the month
  shows load meters and the day's list. Data types `MonthCalendarEvent`, `MonthCalendarSource`, `MonthCalendarPerson`,
  `MonthCalendarAttendee`, `MonthCalendarLabels`, enums `MonthCalendarRsvp`, `MonthCalendarTone`, `MonthCalendarView`,
  and the events `EventCreating`, `EventCreated`, `EventChanged`, `EventDeleted`, `RsvpChanged`, `EventInvoked`,
  `MonthChanged` and `SelectedDateChanged`.
- `SplitBar`: `Description`, `Unit`, `TotalLabel` ("Total"), `SplitBarSegment.IsHidden` (two-way) and the
  `HiddenChanged` event (`SplitBarHiddenChangedEventArgs` with `Segment` and `IsHidden`); template part `PART_Status`
  (`SplitBar.StatusPart`), a polite live region.
- `TocProgress`: `ReadingOffset` (the reading line in pixels below the top of the viewport; chosen headings scroll to
  it), `ShowsTimeLeft` (true) and `ReadingTime` (minutes; estimated from the article's words at 230 a minute when not
  set) for the minutes left beside the title, which roll to each new value and end on Finished with a check.
  `TocProgressLabels` gains `TimeLeft` and `Finished`.

### Changed

- `KeycapKeyboard`: a plain keyboard now shows a text area above the board and types into `Value`; `ShowsText="False"`
  hides it. The compact board follows Arc's 60% layout (no arrow keys; ctrl, opt and cmd on the bottom row unless
  `Platform` is set, Windows boards read ctrl, win and alt). Keys grow up to 54 px unless `KeySize` is set, the board
  is at most 760 px wide, and the keyboard itself is no longer a tab stop (its keys and text area are). A clicked Ctrl,
  Alt or Command key holds only when there are `Bindings`; a clicked Shift latches for the next character. A lit
  `Shortcut` draws its keys in the accent; a clicked key types on pointer down, and `KeyInvoked` still comes on release.
  The theme tokens `KeySize`, `KeyGap`, `KeyDepth` and `PlatePadding` of `KeycapKeyboard` are kept but no longer read.
- `PrizeWheel` looks and moves like a promo wheel (Arc Prize wheel, design reference): a metal rim and hub, radial
  labels, a capsule pointer that bends against the pegs, and a reward panel beside the wheel (title, description and
  hint, then a reward card with the prize, its detail and a code to copy, and the odds list), under it below 736 px of
  width. The panel shows by default; set `IsPanelVisible` to `False` to keep the old wheel-only look. A person spins it
  by flicking the wheel or by holding the hub (or Enter / Space) to wind it up and letting go; a click on the face no
  longer spins it, a click on the hub does. Gesture spins are driven by their speed; `Duration` and `Turns` now apply
  only to spins started from code (`Spin()`, `SpinTo()`). The wheel drifts slowly before its first spin
  (`DriftSpeed`, `IsDriftPaused`). The live region now says "You won {prize}." (`WonAnnouncement`) instead of the prize
  alone. Without a size the wheel is up to 480 px instead of 360. `SizesByWeight` keeps its default (`True`); set it
  to `False` for equal slices. The `PrizeWheel` token values `RimWidth` and `PointerLength` are now in the wheel's
  400-unit drawing box (16 and 29).
- `BranchGraph` was rebuilt as a merge strategy preview, aligned with Arc's Branch graph (ADR 0047): newest commit on
  top, 44 px rows with author, hash and date columns, a strategy control (Before, Merge, Rebase, Squash) instead of the
  playback buttons, caption and speed control, a summary line, a detail card on hover or keyboard focus, and the
  first-load sweep. The `Explainer` members map onto the autoplay cycle (Before → Rebase → Merge → Squash):
  `AutoPlay` starts it, `Pause()` holds it, `StepForward()` picks the next strategy, `Restart()` draws the graph in
  again, `Speed` scales the animations, `AreControlsVisible` shows the strategy control; `IsLooping` has no effect (the
  cycle always repeats). `StartsFinished` skips the sweep and the cycle; `CommitDrawn` and `RevealedCount` follow the
  sweep; `SelectedCommit` is the commit whose card is pinned (it no longer highlights ancestors). `Tag` shows as a pill in
  the branch's color. `BranchGraphSamples.CreateCommits()` returns a new invented history (a pull request on
  `feat/filters`).
- Catalog groups follow uiarc.dev's sidebar (2026-11-14). `BlockCatalog`: the agent blocks (`AgentRun`, `AgentTasks`,
  `AgentApprovals`, `AgentRoutines`, `AgentOrchestrator`, `McpServers`, `KnowledgeBase`, `EvalSuite`, `AgentBuilder`,
  `AgentGallery`) moved from `Ai` to `Agents`; `CallInsights` and `LeadScoring` to `Ai`; `TwoFactorSetup` to `Auth`;
  `OnboardingSurvey` and `SpendAlert` to `Settings`; `WalletCard` to `Commerce`; `ActivityFeed` to `Support`;
  `FeedbackBoard` and `SmartScheduler` to `Projects`; `ComparisonTable` to `Features`; `TeamShowcase` to `Content`; the
  whole-page blocks (`MetricsDashboard`, `MarketTerminal`, `KanbanBoard`, `ProjectBoard`, `GanttTimeline`,
  `WeekCalendar`, `TeamDirectory`, `InboxTriage`, `SupportConversation`, `HelpCenter`, `ProductListing`,
  `ProductDetail`, `InvoiceStudio`) to the Screens groups; blocks within a group are in Arc's order. Code that filters
  `BlockCatalog.Blocks` by a group code may need the new codes. Class names, namespaces and packages are unchanged.
- Source folders follow the groups: `TKCode.Arc.Blocks` screens are under `Screens/<Group>/`; in `TKCode.Arc.Special`,
  `SandText`, `TypewriterTerminal` and `KeycapKeyboard` are under `Type/`, `Photos/` is `Galleries/`, the docks and tabs
  under `DocksTabs/` (with `MagnifyDock`), `EmojiPicker` under `Pickers/`, `ConfirmPopover` and `ShareAccess` under
  `Overlays/`, `UndoToast` under `Messages/`, `MegaMenuMorph` and `TocProgress` under `Navigation/`. No type moved to
  another package.
- **`SandText` is now a falling-sand headline** (`TKCode.Arc.Special`, ADR 0047): grains pour into the letters from above,
  the pointer (mouse, pen or a dragging finger) digs through them and the grains pile up under the text, the letters heal
  about 0.7 s after the last dig and the spilled sand disappears, and a new `Text` collapses the old letters into dunes
  while the new word pours in. The control fills its width and is 1.55 em tall (it measured to its text before), uses the
  accent color and the Medium weight, takes no keyboard focus (it was a button with `Trigger="Click"`) and reads as a
  heading. Under reduced motion the letters are always formed and a new text swaps at once. `IsDissolved`, `Dissolve()`,
  `Gather()` and `Toggle()` keep working: the letters fall and disappear, and pour back. `Gathered` is raised whenever a
  pour leaves the letters whole (first show, a new text, `Gather()` or healing); `Dissolved` when the last grain has gone.
- `TocProgress` follows Arc's table of contents progress: the rail is now a line that steps into one lane per heading
  level with an S bend between levels, a 1.5px track, the read part in the accent and a 7px marker with a small gap
  around it; each section fills the line from its heading to the next, and the reading position follows the scroll on a
  critically damped spring. Rows use 13px regular text (the current row is no longer medium weight), wrap instead of
  ending in an ellipsis, brighten upcoming rows on hover and show a quiet fill under the keyboard focus ring. Every row is
  now a tab stop. Near the end of the article the reading line eases down to the bottom of the viewport. The header shows
  the minutes left instead of the percentage by default; `ShowsTimeLeft="False"` brings the percentage back
  (`ShowsPercent`). A chosen heading no longer stays highlighted for the whole glide: the marker traces through the
  sections in between (`ActiveChanged` is raised for each), and a heading the article cannot bring to the line stays
  current until the reader scrolls. Before the first heading `ActiveIndex` is still -1, but the first row shows as current.
- `SplitBar` looks and moves like Arc's Split bar (design reference, ADR 0047): a 44 px bar with tinted parts and a solid
  strip at each part's end, labels inside the parts that fit them and in a lane with leader lines for the others, a
  readout that swaps between the total and the highlighted part, and a legend of toggles. Highlighting widens the part
  (at least 4.5% of the bar, or enough for its label) instead of lifting it, and dims the others to half. Shares read
  with one decimal; legend entries show the share, or the value with `ShowsPercent="False"` (they showed both), and
  `IsSumVisible` now shows or hides that readout. Keyboard: focusing the bar no longer highlights the first part, the arrow keys wrap, and Enter or
  Space switch the highlighted part off after `SegmentInvoked` unless a handler marks the event handled. Default colors
  are series 1 to 4 then two neutrals (they were lighter rounds of the four series). The `SplitBar` token keeps its
  names with new values (`BarHeight` 44, `SegmentGap` 2, `DimOpacity` 0.5, `HighlightLift` 0, `DotSize` 12,
  `LegendItemGap` 4, `LegendLineGap` 2) and gains geometry, type and fill values for the new parts.

### Deprecated

Nothing is removed. Each of these keeps working, is marked `[Obsolete]` and stays for at least two stable releases.

- **`SandText.Trigger`**: use `IsDigEnabled`. `Trigger="None"` sets `IsDigEnabled` to false,
  `Click` and `Hover` set it to true; the pointer digs in both cases.
- **`SandText.Drift`, `Duration`, `Distance` and `MaxGrains`**: they keep their values but no longer change anything,
  because the sand follows fixed physics with one grain per `GrainSize` cell. Use `DigRadius` for the reach of the pointer
  and `GrainSize` for the grain size. The enums `SandTextTrigger` and `SandTextDrift` stay for these members.
- `BranchGraph.IsNewestFirst` (and `IsNewestFirstProperty`): no longer has an effect, the newest commit is always on top.
  Remove it.
- `BranchGraphLabels.Ready`, `Drawing`, `Paused`, `Done`, `Speed`, `ReadyCaption`, `FirstCaption`, `CommitCaption`,
  `BranchCaption`, `MergeCaption`, `TagCaption` and `DoneCaption`: the graph has no status line, caption or speed control
  any more; they keep their values but are not shown. Use `BeforeSummary`, `MergeSummary`, `RebaseSummary` and
  `SquashSummary` for the words under the graph.

### Fixed

- `ColorPicker`: an empty label no longer reserves a blank line in the trigger or popup header, keeping the hex value
  vertically centered beside its color chip. Labels changed while the panel is open update their visibility too.
  The morphing header now meets the actual trigger's chip size and text position when folding back after Done,
  including Small's 24px chip and hex-only line, without changing the fully open panel layout. The label line moves
  with the hex as it folds, so the hex no longer slides through it.
- `UserMenu` follows the app's language ([#123](https://github.com/AIDotNet/TKCode.Arc/issues/123)): the Status, Theme and Sign out rows, "Signing out", the status and theme
  choice names and the accessible names were always English. They now come from the new `UserMenuLangResourceKind`
  catalog (en-US, zh-CN, zh-TW) and change when the language does, even while the menu is open.
- Video on Android (`TKCode.Arc.Video.Native`): playback no longer closes the app when the platform throws. A Java
  exception from `MediaPlayer` or `ImageReader` (listing the tracks, creating the picture reader, `Start`, an unsupported
  playback rate, an image the decoder produced in a format the reader refuses) used to leave the `MediaPlayer` callback or
  the frame callback and end the process. Loading, starting and a failed picture reader now put the player in
  `VideoPlaybackState.Failed` and raise `Failed`; volume, looping, rate, seeking, a text track list and a single unreadable
  frame are skipped (traced). A frame whose planes are smaller than their strides promise is dropped instead of throwing
  `IndexOutOfRangeException`.
- Charts: a `LineChart` (and the other charts that share its tooltip) narrower than the tooltip's minimum width no
  longer throws `ArgumentException` from `Math.Clamp` while laying out; the tooltip shrinks to the plot.
- `DonutChart` and `BarChart` placed in a `Card`: the large total (`PART_CenterValue`) and value (`PART_ValueText`)
  no longer inherit the card body's 1.4 × 14px line height, which clipped them; they keep the font's own line height.

## 1.1.0 - 2026-11-13

The first feature release after 1.0.0. It brings together everything shipped in `1.1.0-preview.1` to `1.1.0-preview.7`
(`1.1.0-preview.5` was prepared but never published; its changes first shipped in preview.6): new components in every
package (`TreeSelect`, `Form`, `RadialMenu`, `OnScreenKeyboard`, `WindRoseChart`, the Special glass, docks, photo and
data groups, 59 blocks), the video packages on NuGet, apps' feedback on `PageHeader`, `Dialog`, `Drawer`, `Slider`,
`Popover` and the settings blocks, one convention for item classes and selection events, and a lot of fixes. **There are
no breaking changes from 1.0.0** (an API comparison of the nine packages that shipped in 1.0.0 and have a `net10.0`
build, `TKCode.Arc`, `.Core`, `.Foundation`, `.Blocks`, `.AdvancedCharts`, `.Special`, `.Workflow`, `.Dock` and `.Mobile`,
found none), and nothing is removed: the few members that were renamed stay as `[Obsolete]`
aliases (see Deprecated). Install it without `--prerelease`. The notes of each preview, with every detail and issue
link, follow below.

### Upgrading from 1.0.0

- **Packages**: they depend on Avalonia 12.1.5 or any later 12.x release (`[12.1.5, 13.0.0)`), so an app can update
  Avalonia within version 12 without waiting for an Arc release. All packages are still released on one version; keep
  them on the same one. `TKCode.Arc.Video`, `.Video.Native` and `.Video.Browser` are new on NuGet (23 packages in all).
- **Look and behavior changes you may notice**: the avatar status dot follows the avatar's size (it was always the
  10 px medium dot); an `InlineEdit` multiline field keeps 38 px for its buttons instead of 66; a validation error on a
  bound value now marks `Checkbox`, `TimePicker` and `TagInput` invalid; `Gauge` numbers scale with a small ring;
  `ArcWindow` draws its top frame line on Windows; `TilePanel.IsAutoFill` also fills holes from the side and from below;
  `ChatThread` bubbles follow the theme's corner style; loaders hold still and breathe in opacity under reduced motion
  instead of freezing. In Arc Mobile a `Sheet` or `ActionSheet` in a page keeps the page's bottom inset unless
  `SafeAreaBottom` is set (set it to `0` for the old layout).
- **`Sidebar`** collapses again when it is made narrower or wider: set `ExpandedWidth` instead of `Width`. Under
  NativeAOT or trimming map its `ItemsSource` with the new `*MemberBinding` properties.
- **Moved**: `AvatarUpload` moved from `TKCode.Arc.Special` to `TKCode.Arc` (same namespace and API; `UseArcControls()`
  now registers it and `UseArcSpecial()` no longer does).
- **Deprecated members** keep working; move to the new names when convenient (see Deprecated).

### Added

- **`TKCode.Arc`, inputs and selection**: `TreeSelect` (one or many nodes, three-state checks, search, thousands of
  nodes); `Rating`; `ToggleGroup` and `SlotText`; `RangeHistogramSlider`, `RulerSlider` and `ThumbDiameter` /
  `TrackThickness` on every slider; `Size` on `Combobox`, `MultiSelect`, `TreeSelect` and `Cascader`; `Form` and
  `FormItem` with data validation on the value properties of the Arc fields (`Checkbox`, `Switch`, `NumberField`,
  `DatePicker`, `Select`, `Slider` and many more); `OnScreenKeyboard` (QWERTY, number and PIN pads, your own
  layouts); public item containers `RadioGroupItem`, `RadioCard` and `ToggleGroupItem`.
- **`TKCode.Arc`, layout and feedback**: `Sticky` (like CSS `position: sticky`); `BackToTop`; `RadialMenu`;
  `OnboardingChecklist`; `SplitBar`, `MetricTicker` and `PresenceStack`; `Popover` hover trigger (`TriggerMode`,
  `OpenDelay`, `CloseDelay`, `HasShadow`); `ButtonVariant.Text`; `Drawer` full screen, custom header, grabber and size;
  `Dialog.ShowHeader`; `Tooltip.ShowOnDisabled`; `WindowCaptionButtons`; `WaterfallPanel.ItemSizing` and
  `TilePanel.IsAutoSpan` (items of one template lay out by themselves); `InlineEdit.ReserveActionSpace` and `Labels`;
  `EmptyState.Size`; more `AvatarStatus` values (`Busy`, `Away`, `Connecting`) and `AvatarSize.LargePlus`; diff
  coloring in `CodeBlock`, Markdown fences and the rich text editor; `AvatarUpload` checks files by their first bytes
  and saves PNG or JPEG.
- **`TKCode.Arc.Core`**: `ArcMotion.MaxFrameRate` caps how often live loops repaint; content-width tokens
  (`ContentMaxWidthSM` to `XL`) and media tokens (`MediaSizeSM` to `XL`); the `ArcBusyPulse` reduced-motion pulse.
- **`TKCode.Arc.Blocks`**: 59 new blocks in AI (`AgentRun`, `ResearchRun`, `AgentTasks`, `McpServers`, `KnowledgeBase`,
  `EvalSuite` and more), support and content, commerce and finance, analytics and projects, marketing sections (`HeroSection`,
  `FaqSection`, `ContactSection`, `StatsBand`, `BlogGrid`, `ComparisonTable`, `ChangelogFeed`, `LogoMarquee`), and app shell, auth
  and settings (`DocsSidebar`, `InboxSidebar`, `SelectionToolbar`, `TwoFactorSetup`, `ImportWizard`). `Sidebar` gets
  `ExpandedWidth`, `SelectionChanged` and item visibility; `PageHeader` gets `IsHeaderOnly`, `Size` and `IsTitleBar`;
  `CommandPalette` can list results from the app (`IsFilteringEnabled`); `SettingsPage.SelectedValue`,
  `SettingsSection.BadgeTone`, `SettingsRow.Details` and `Leading`.
- **`TKCode.Arc.Special`**: new groups, designed independently from the components' names: Glass (`GlassCard`,
  `GlassMenu`, `GlassSegmented`, `GlassTabBar`), Docks and tabs (`MorphNav`, `LiquidTabBar`, `OrbitMenu`, `ActionMorph`,
  `ShareSheet`, `ToolDock`), Photos (`ProductGallery`, `LightboxGallery`, `PhotoGrid`, `CoverFlow`), Data and widgets
  (`BookingPill`, `ActivityRings`, `TimeDial`, `DateReel`, `KeycapKeyboard`), Inputs and publishing (`EmojiPicker`,
  `ConfirmPopover`, `UndoToast`, `MegaMenuMorph`, `TocProgress`, `ShareAccess`), the explainers `DnsResolution`,
  `ModelTraining` and `BranchGraph`, and Playful and Cursor (`SandText`, `TypewriterTerminal`, `PrizeWheel`,
  `MagnifyDock`, `ImageTrail`).
- **`TKCode.Arc.AdvancedCharts`**: `WindRoseChart`.
- **`TKCode.Arc.Mobile`**: `ListCell`, `ListItem.Leading`, `Picker`, `RadioCards`, `ActionSheetItem.IsChecked`,
  `Page.InheritedSafeArea`.
- **Video on NuGet**: `TKCode.Arc.Video`, `.Video.Native` and `.Video.Browser` (`VideoPlayer` and `VideoSurface` over
  Media Foundation, AVFoundation or GStreamer, and the browser's video element in WebAssembly).
- **Gallery** (now its own repository, [AIDotNet/ArcGallery](https://github.com/AIDotNet/ArcGallery)): docs and demos for
  every new component in English, 简体中文 and 繁體中文.

### Changed

- **Item classes and selection events follow one convention** ([#117](https://github.com/AIDotNet/TKCode.Arc/issues/117),
  [#114](https://github.com/AIDotNet/TKCode.Arc/issues/114)): `IsEnabled` and `IsVisible` on the item classes of
  `Sidebar`, `DocsSidebar`, `InboxSidebar`, `SiteHeader`, `Stepper`, `SegmentedControl`, `ToggleGroup`, `RadioGroup`,
  `RadioCards`, `BillingToggle`, `CommandPalette` and `SelectionToolbar`; `SelectionChanged` on every control with a
  selection and `ItemInvoked` for "the user chose it". A published member is from now on never removed or renamed in one
  step; it stays as `[Obsolete]` and is deleted only in a new major version, after two stable releases.
- **Performance**: `GhostMascot`, `CubeMascot`, `AiMascot`, `LiquidTabBar`, `AiSpark` and `RadarChart` allocate far less
  per frame and look the same.
- **The gallery moved to its own repository**; the packages are unchanged.

### Fixed

- **Under NativeAOT**, `Sidebar` no longer produces trim warnings (new `LabelMemberBinding`, `KeyMemberBinding`,
  `IconMemberBinding`, `BadgeMemberBinding`, `IsEnabledMemberBinding`, `ChildrenMemberBinding`).
- **Layout**: `Combobox` is as tall as its trigger again; `Slider` and `ElasticSlider` without a label and readout keep
  no empty header row; `TextFilterBox` and `NumberFilterBox` no longer overlap; the avatar status dot and `InlineEdit`
  multiline reserve use their documented sizes; `Gauge` numbers stay inside a small ring; `Table` no longer throws on a
  narrow phone layout or after a source change without layout; `SettingsGroup` rows from `ItemsSource` have no stray
  hairline; `ListGroup` with a `ListItem` template no longer wraps the row twice.
- **Popups and overlays**: `Dialog`, `Drawer`, `BottomSheet` and `Tooltip` no longer show dark square corners below
  rounded ones; `MegaMenuMorph` no longer opens and closes while the pointer rests on a trigger; the content of a modal
  appears once in the logical tree; `OrbitMenu` opens once.
- **Motion**: loaders and spinners no longer freeze under reduced motion.
- **Bindings**: `ToggleGroup` with a custom `SelectedValueBinding` reports the bound value.
- **Windows**: `ArcWindow` draws its top edge; the gallery app starts again on Windows 10 builds before 21H2.

### Deprecated

Nothing is removed. Each of these keeps working, is marked `[Obsolete]` and stays for at least two stable releases; it can
only be deleted in a new major version.

- **`IsDisabled` and `IsDisabledProperty` on `SegmentedOption`, `ToggleGroupOption`, `RadioOption` and `RadioCardOption`**:
  use `IsEnabled`, which is the inverse (`IsDisabled="True"` becomes `IsEnabled="False"`). The two stay in step.
- **`ItemSelected` and `ItemSelectedEvent` on `CommandPalette`, `CommandPaletteDialog`, `ExpandingSearch` and
  `AiCommandPalette`**: use `ItemInvoked`; both are raised, so a handler on the old name keeps being called.
- **`ToolDock.ItemChosen` and `ItemChosenEvent`** (new in preview.5, never in a stable release): use `ItemInvoked`.

### Known limitations

- `TKCode.Arc.Mobile` is previewed in a desktop phone frame and is not yet verified on Android or iOS devices.
- `PdfViewer`: documents without embedded Chinese, Japanese or Korean fonts depend on the machine's fonts, there is no
  touch drag selection, plain-text web addresses are links only with PDFium, and the Liberation fonts are not in the
  browser package.

## 1.1.0-preview.7 - 2026-11-13

New components: `Form` and `FormItem`, with data validation on the value properties of the Arc fields
([#85](https://github.com/AIDotNet/TKCode.Arc/issues/85)), `RadialMenu` ([#82](https://github.com/AIDotNet/TKCode.Arc/issues/82)),
`OnScreenKeyboard` ([#73](https://github.com/AIDotNet/TKCode.Arc/issues/73)) and `WindRoseChart`
([#65](https://github.com/AIDotNet/TKCode.Arc/issues/65)). Arc Mobile gets `ListCell`, `ListItem.Leading`, `Picker`,
`RadioCards` and sheets that keep the page's bottom safe area free ([#111](https://github.com/AIDotNet/TKCode.Arc/issues/111)).
Item classes get `IsEnabled` and `IsVisible`, and controls with a selection get `SelectionChanged`, and a `Size="Small"`
`Combobox` measures 36 again ([#121](https://github.com/AIDotNet/TKCode.Arc/issues/121)). Nothing is removed: renamed
members stay as `[Obsolete]` aliases (see Deprecated). One behavior change, in Arc Mobile: a sheet in a page now keeps
the page's bottom inset unless `SafeAreaBottom` is set (see Changed). Install it with `--version 1.1.0-preview.7` (or
`--prerelease`).

Item classes and selection events get one convention ([#117](https://github.com/AIDotNet/TKCode.Arc/issues/117)),
starting with `Sidebar` ([#114](https://github.com/AIDotNet/TKCode.Arc/issues/114)). From now on a published member is
never removed or renamed in one step: the old one stays as `[Obsolete]`, forwards to the new one, and is listed here with
its migration; it is deleted only in a new major version, after at least two stable releases.

### Added

- **`Sidebar.SelectionChanged`** ([#114](https://github.com/AIDotNet/TKCode.Arc/issues/114), `TKCode.Arc.Blocks`): a routed
  event raised whenever `SelectedItem` changes, whether a page was chosen, `SelectedItem` or `SelectedKey` was set in code
  or through a binding, or the selection was cleared. `SidebarSelectionChangedEventArgs` carries `OldItem`, `NewItem`,
  `OldKey` and `NewKey`. Choosing the page that is already selected raises `ItemInvoked` only, as before.
- **`SidebarItem.IsVisible` and `SidebarSection.IsVisible`** ([#114](https://github.com/AIDotNet/TKCode.Arc/issues/114),
  `TKCode.Arc.Blocks`): a hidden page (or section) takes no room, leaves the arrow keys, type-ahead, the filter and the rail
  menu, and a hidden parent hides its pages. The page stays in the collection and keeps being selected when it is the
  selected page; only the selection block is not drawn. For data-bound pages, `IsVisibleMember` and `IsVisibleMemberBinding`
  read a data member like `IsEnabledMember` does. The default (`true`) changes nothing.
- **`IsEnabled` and `IsVisible` on the item classes of the navigation and option controls**
  ([#117](https://github.com/AIDotNet/TKCode.Arc/issues/117)): `DocsSidebarPage`, `InboxSidebarFolder`,
  `InboxSidebarLabel`, `SiteHeaderItem`, `StepperStep`, `SegmentedOption`, `ToggleGroupOption`, `RadioOption`,
  `RadioCardOption` and `BillingToggleOption` get both; `DocsSidebarSection`, `CommandPaletteItem` and `SelectionToolbarAction` get `IsVisible` (the
  last two already had `IsEnabled`). A hidden item takes no room and is skipped by the arrow keys, type-ahead, the search
  and the filter; a disabled one is dimmed and skipped by the arrow keys. Both follow later changes. When the hidden option
  is the selected one, the control keeps its selection and only the indicator is not drawn. `DocsSidebar.GetAdjacentPage`
  skips hidden and disabled pages. In a `Stepper` a hidden step is as if it were not in the list (`CurrentIndex` counts the
  visible steps) and a disabled completed step cannot be chosen. The default (`true`) for both changes nothing.
- **`SelectionChanged` events** ([#117](https://github.com/AIDotNet/TKCode.Arc/issues/117)): `InboxSidebar`
  (`InboxSidebarSelectionChangedEventArgs`: `OldKey`, `NewKey`, `NewFolder`, `NewLabel`), `DocsSidebar`
  (`DocsSidebarSelectionChangedEventArgs`: `OldKey`, `NewKey`, `NewPage`; raised when `CurrentKey` changes), `ToolDock`
  (`ToolDockSelectionChangedEventArgs`: `OldValue`, `NewValue`) and `CoverFlow`, `PhotoGrid` and `ProductGallery`
  (`PhotosSelectionChangedEventArgs`: `OldIndex`, `NewIndex`). Each is raised when the selection changes, however it
  changed, and not when the same one is chosen again; `ItemInvoked` stays the "the user chose it" event.
- **`ToolDock.ItemInvoked`** ([#117](https://github.com/AIDotNet/TKCode.Arc/issues/117)): the new name of `ItemChosen`
  (see Deprecated).
- **`WindRoseChart`** ([#65](https://github.com/AIDotNet/TKCode.Arc/issues/65), `TKCode.Arc.AdvancedCharts`): a wind
  rose. Each direction sector is a petal stacked by wind-speed bin from a calm circle outward, on a percent (calm
  included) or count axis with an automatic or fixed maximum and step; the calm share sits in the centre. 8, 16 or 32
  sectors get compass labels in the current language (any count from 4 to 72 works), with a start angle, clockwise or
  counter-clockwise sectors and custom labels. Bins have their own limits, labels and colors, or a light/dark-aware ramp
  from the theme's first chart color, and a legend whose entries highlight their bin. Data come as `WindRoseRow`
  (direction + values per bin), `WindRoseRecord` (direction, bin, value) or any objects through member bindings, and
  `WindRoseBinning.Bin` turns raw observations (degrees and speed) into rows and a calm count. New data springs every
  band to its new length; hover and the arrow keys read a sector with a tooltip and a screen-reader reading,
  `ItemInvoked` reports a chosen sector and, with `IsSelectionEnabled`, `SelectedIndex` and `SelectionChanged` follow it.
- **Mobile `ListCell`** ([#111](https://github.com/AIDotNet/TKCode.Arc/issues/111), `TKCode.Arc.Mobile`): a row of a
  `ListGroup` that holds any content (text, a QR code, a button of its own) and does not respond to a press. It has a
  `ListItem`'s height, padding and separator, so cells and items mix in one group, and the group uses it as the row
  whether it is written inline or is the root of the `ItemTemplate`.
- **Mobile `ListItem.Leading`** ([#111](https://github.com/AIDotNet/TKCode.Arc/issues/111), `TKCode.Arc.Mobile`): any
  content before the title, such as an avatar. It shares the first column with `Icon` (and replaces it when both are
  set), so the `Subtitle` stays beside it instead of moving under it. New `ListItemToken` tokens: `LeadingMargin` and the
  avatar sizes `AvatarSizeSM` / `MD` / `LG` / `XL` / `2XL` (32 / 40 / 48 / 64 / 88), usable as
  `{arcm:ListItemTokenResource AvatarSizeXL}`.
- **Mobile `Picker`** ([#111](https://github.com/AIDotNet/TKCode.Arc/issues/111), `TKCode.Arc.Mobile`): a list row that
  shows the current value at its end (or `PlaceholderText`) and opens an action sheet of the choices with the current one
  checked. `ItemsSource` or inline `Items`, two-way `SelectedItem` and `SelectedIndex`, `DisplayMemberBinding` or
  `ItemTemplate` for the text, `SheetTitle`, `SheetMessage`, `CancelText` and `IsOpen`; `SelectionChanged`
  (`PickerSelectionChangedEventArgs`) for every change and `ItemInvoked` when a row is chosen. It opens over the page it
  is in without anything added to the page, and Enter or Space open it.
- **Mobile `ActionSheetItem.IsChecked`** ([#111](https://github.com/AIDotNet/TKCode.Arc/issues/111),
  `TKCode.Arc.Mobile`): a check mark at the end of the row that is the current choice (`:checked`), with the label kept
  centered. New `ActionSheetItemToken` tokens `CheckExtent` and `CheckedContentMargin`.
- **Mobile `RadioCards`** ([#111](https://github.com/AIDotNet/TKCode.Arc/issues/111), `TKCode.Arc.Mobile`): a grid of
  selectable cards (`RadioCard`, from `RadioCardOption`s with `Value`, `Label`, `Description`, `Icon`, `IsEnabled` and
  `IsVisible`, or from `ItemsSource`) in `Columns` equal columns. A ring glides to the selected card and its radio dot
  springs in; a press shades the card (and scales it under full motion), with no hover state. `ShowIndicator="False"`
  leaves the ring alone for compact swatches. One tab stop, arrow keys move through the grid. Token identities
  `MobileRadioCards` and `MobileRadioCard`.
- **`Page.InheritedSafeArea`** ([#111](https://github.com/AIDotNet/TKCode.Arc/issues/111), `TKCode.Arc.Mobile`): the page
  passes its `SafeArea` down as an inherited attached property (read it with `Page.GetInheritedSafeArea`); it is the
  page's safe area in `Overlay` and zero in the header, content and footer, which the page already insets.
  `Sheet.EffectiveSafeAreaBottom` is the space a sheet keeps under its content.
- **`Form` and `FormItem`** ([#85](https://github.com/AIDotNet/TKCode.Arc/issues/85), `TKCode.Arc`, new `Forms/` folder): a
  light form scope. The rules stay in the view model (`INotifyDataErrorInfo`, for example CommunityToolkit.Mvvm's
  `ObservableValidator`); the form collects the errors the bindings report through Avalonia's `DataValidationErrors`
  (no reflection, AOT and trimming safe) and decides when and where they show. A `FormItem` (a `Field`) joins the nearest
  form when it enters the logical tree, so items in an `ItemsControl` template need no registration; it draws the label
  with a required asterisk or "Optional" mark (`IsRequired`, `RequiredIndicator`), the description, a "Checking…" row while
  `IsValidating`, and the first error (`Errors` keeps all of them; an explicit `ErrorMessage`, such as a server error,
  wins and shows at once). Inherited attached properties set on the form, a section or an item: `LabelPlacement` (Top, or
  Left in a column that lines up through `Grid.IsSharedSizeScope`), `LabelWidth`, `ErrorTrigger` (Change, Blur (default) or
  Submit), `ErrorPlacement` (Inline, Tooltip or None), `RequiredIndicator` and `IsReadOnly`. `SubmitAsync()` shows every
  error, runs `ValidateCommand`, waits for running asynchronous checks, then raises `SubmitFailed`
  (`FormSubmitFailedEventArgs`: `InvalidItems`, `FirstInvalidItem`, `FormErrors`, `SuppressFocus`) and scrolls to and
  focuses the first invalid item in document order, or raises `Submitted` and runs `SubmitCommand`. Also `Validate()`,
  `ValidateAsync()`, `ResetFields()` (`ResetCommand`, `FieldsReset`), `ClearValidation()` (the issue's `ClearValidate()`),
  `FocusFirstError()`, `GetInvalidItems()`, read-only `HasErrors`, `ErrorCount`, `IsValidating` and `IsSubmitAttempted`, the
  optional `ErrorSource` (the view model's `HasErrors` covers fields that are not mounted; its entity-level errors are in
  `FormErrors`), `IsValidationEnabled` on the form and on items (disabled, hidden and read-only items are skipped too) and
  `arc:Form.Action="Submit"` / `"Reset"` for buttons (with `IsDefault="True"` Enter submits). Arc fields inside an item
  leave their label and error rows to it and turn red only while it shows its errors. A failed submit announces one
  summary ("2 fields need attention") instead of every error; the texts are localized (en-US, zh-CN, zh-TW). Tokens
  `FormToken` and `FormItemToken`.
- **Data validation on the value properties of the Arc fields** ([#85](https://github.com/AIDotNet/TKCode.Arc/issues/85)):
  a view model's error on a bound value now reaches the control, as it already did for `Text` and `SelectedItem`, so these
  controls work in a `Form`: `Checkbox` and `Switch` (`IsChecked`); `NumberField`, `MoneyInput` and `PhoneInput` (`Value`)
  and `DatePicker` (`SelectedDate`), which show the error in their own error row like `Text` errors; `TimePicker`
  (`SelectedTime`), `DateRangePicker` (`SelectedRange`), `ColorPicker` (`Color`) and `TagInput` (`Value`), which show it in
  their error row and get a read-only `EffectiveErrorMessage` (the explicit `ErrorMessage`, else the validation message);
  `Select`, `Combobox`, `MorphSelect`, `MultiSelect`, `RadioGroup`, `RadioCards`, `SegmentedControl`, `ChipGroup` and
  `ToggleGroup` (`SelectedValue`, `SelectedIndex`, and `SelectedItems` on `MultiSelect` and `ChipGroup`); `Cascader`
  (`SelectedItem`, `SelectedValue`), `TreeSelect` (`SelectedItem`, `SelectedValue`, `SelectedValues`), `Slider` (`Value`,
  `LowerValue`, `UpperValue`), `Rating`, `ScrubInput` and `ShortcutRecorder` (`Value`) and `EnumSelector` (`SelectedEnum`).
  Like Avalonia, a control keeps one set of errors: with two validated properties bound, the last report wins.
- **`Field` hooks for derived fields** ([#85](https://github.com/AIDotNet/TKCode.Arc/issues/85)): the protected
  `GetLabelTarget()` (the control the label names and focuses), `GetAutomationErrorText()`, `UpdateContentAutomation()` and
  `LabelElement`, used by `FormItem`.
- **`RadialMenu`** ([#82](https://github.com/AIDotNet/TKCode.Arc/issues/82), `TKCode.Arc`): a pie menu of
  `RadialMenuItem` commands (`Header`, `Icon`, `Command`, `CommandParameter`, `IsEnabled`, `IsVisible`) in a full circle or
  a sector (`StartAngle`, `SweepAngle`, `InnerRadius`, `OuterRadius`, `SectorGap`). Attach it to any control with
  `arc:RadialMenu.Menu`: by default a right press or a press and hold opens it at the pointer (`Trigger`: `RightPress`,
  `Hold`, `Click`), and the ContextMenu key or Shift+F10 opens it on the control. Click an item, or keep holding, move
  toward an item and release (the direction chooses, even beyond the ring; releasing in the centre cancels), or use the
  arrow keys, Tab, a letter and Enter. `ItemInvoked`, each item's command and `ItemInvokedCommand` report the choice;
  `SelectedItem` (two-way, with `SelectionChanged`) is the highlighted item, which the centre names. `ItemsSource`,
  `ItemTemplate` and `TextSelector` cover MVVM; `IsOpen`, `PlacementTarget`, `Placement`, `Open`, `OpenAt` and `Close`
  open it from code. Near the edge of the window the ring shifts so it stays whole. Docs page in the gallery under
  Extras.
- **`OnScreenKeyboard`** ([#73](https://github.com/AIDotNet/TKCode.Arc/issues/73), `TKCode.Arc`, Extras › Content): a
  touch keyboard for kiosks, touch panels and HMIs without a physical keyboard. `Preset` picks QWERTY (letters, a numbers
  and symbols page and a second symbols page, Shift with caps lock on a double tap), a number pad with the culture's
  decimal separator (`Numeric`, `SignedNumeric`) or a PIN pad (`Digits`); `Layout` takes your own
  `OnScreenKeyboardLayout` of pages, rows and `OnScreenKeyboardKey`s, so other languages and special keypads are data.
  Keys type into the focused text input of the window (Arc `Input`, `Textarea`, `NumberField`, Avalonia `TextBox`...) or
  into `Target`, through Avalonia's text input event (so the caret and selection are respected) and, for Backspace,
  Enter, Tab and the arrows, as key presses; they never take focus. Backspace and the arrows repeat while held
  (`RepeatDelay`, `RepeatInterval`, `TimeProvider`). `ItemInvoked` is raised for every key and can be handled to take a
  key over (a PIN display, a Clear key). The attached `OnScreenKeyboard.Popup` / `PopupLayout` opens a keyboard under a
  field while it has focus.

### Changed

- **Mobile `Sheet` and `ActionSheet` keep the page's bottom safe area free by themselves**
  ([#111](https://github.com/AIDotNet/TKCode.Arc/issues/111), `TKCode.Arc.Mobile`): a sheet in `Page.Overlay` whose
  `SafeAreaBottom` is not set now leaves the bottom of the page's `SafeArea` free under its content, so binding
  `SafeAreaBottom` to the page is no longer needed. A set `SafeAreaBottom` (a value, a style or a binding) still wins;
  set it to `0` to keep the old layout. Where the safe area is zero (desktop, the tests) nothing changes.
- **A validation error now marks `Checkbox` and `TimePicker` invalid** ([#85](https://github.com/AIDotNet/TKCode.Arc/issues/85)):
  `Checkbox.IsInvalid` is also true while the `IsChecked` binding reports an error (the square takes the danger border),
  and `TimePicker.IsInvalid` while the `SelectedTime` binding does; `TagInput.IsInvalid` follows its `Value` binding the
  same way. Without a binding error nothing changes. Inside a `FormItem` the fields turn invalid only while the item shows
  its errors.
- **`Form.IsReadOnly` reaches the read-only editors** ([#85](https://github.com/AIDotNet/TKCode.Arc/issues/85)): the
  `IsReadOnly` of the Arc text fields, `Cascader`, `TreeSelect`, `Rating`, `TokenTextEditor` and `RichTextEditor` reads true
  while an ancestor sets `arc:Form.IsReadOnly="True"`. Their own default (`false`) is unchanged.

### Fixed

- **`Combobox` is as tall as its trigger again** ([#121](https://github.com/AIDotNet/TKCode.Arc/issues/121)): its
  popup sat in the template's stack panel, whose spacing added 8px below the frame, so a `Size="Small"` Combobox measured
  44 instead of 36 and sat 4px higher than a `Size="Small"` button beside it. The `Height="36"` workaround can go.
- **`ElasticSlider` without a label and without a readout no longer keeps its header row** (follow-up to
  [#101](https://github.com/AIDotNet/TKCode.Arc/issues/101)): the same empty header, and the 8px gap below it, pushed
  the control row down. With `IsValueVisible="False"` and no `Label` both leave the layout (`:headerless`).

### Deprecated

Nothing is removed. Each of these keeps working, is marked `[Obsolete]` and stays for at least two stable releases; it can
only be deleted in a new major version.

- **`IsDisabled` and `IsDisabledProperty` on `SegmentedOption`, `ToggleGroupOption`, `RadioOption` and `RadioCardOption`**
  ([#117](https://github.com/AIDotNet/TKCode.Arc/issues/117)): use `IsEnabled`, which is the inverse (`IsDisabled="True"`
  becomes `IsEnabled="False"`). The two stay in step in both directions, so XAML, bindings and code written against either
  name behave the same. The controls and the gallery use `IsEnabled` now.
- **`ToolDock.ItemChosen` and `ItemChosenEvent`** ([#117](https://github.com/AIDotNet/TKCode.Arc/issues/117)): use
  `ItemInvoked`. Both are raised for every choice, so a handler on the old name keeps being called.
- **`ItemSelected` and `ItemSelectedEvent` on `CommandPalette`, `CommandPaletteDialog`, `ExpandingSearch` and
  `AiCommandPalette`** ([#117](https://github.com/AIDotNet/TKCode.Arc/issues/117)): use `ItemInvoked`, which is raised for
  the same choice (the event argument types keep their names). Both are raised, so a handler on the old name keeps being
  called; in XAML, `ItemSelected="OnPicked"` becomes `ItemInvoked="OnPicked"`. The project templates (`ArcAdminApp`,
  `ArcDevtoolApp`) and the gallery use `ItemInvoked` now.

## 1.1.0-preview.6 - 2026-11-13

The first published build since 1.1.0-preview.4. 1.1.0-preview.5 was prepared but never pushed to NuGet, so this release
also carries everything listed under it below. New here: the `ImportWizard` block (a four step CSV import with column
matching, inline fixes and batched import), `Size` on `Combobox`, `MultiSelect`, `TreeSelect` and `Cascader`, hover
popovers and `ButtonVariant.Text`, sizable slider thumbs and tracks, and a slider without a header row. The gallery and
docs site now live in their own repository, [AIDotNet/ArcGallery](https://github.com/AIDotNet/ArcGallery). No breaking
changes from 1.1.0-preview.5. Install it with `--version 1.1.0-preview.6` (or `--prerelease`).

### Added

- **`ImportWizard`** (`TKCode.Arc.Blocks`, Blocks › Developer): a four step CSV import in one card. Drop or choose a file
  and preview it, match its columns to your fields with a confidence for each guess, fix or clean up the cells with
  problems while the counts roll down, then import the good rows in batches and read the summary. Describe the fields as
  `ImportTarget`s (header names, synonyms, a validator, a safe fix, a value sniffer), send batches with
  `ImportBatchAction` and read `Completed`; with no action the import is simulated. Built from Arc's Pro Import wizard as
  a design reference (ADR 0045) with our own code, copy and sample data.
- **`Popover.TriggerMode`, `OpenDelay`, `CloseDelay` and `HasShadow`** ([#101](https://github.com/AIDotNet/TKCode.Arc/issues/101)):
  `TriggerMode="Hover"` opens the panel after the pointer rests on the trigger for `OpenDelay` (100 ms) and closes it once
  the pointer has been away from both the trigger and the panel for `CloseDelay` (140 ms). Hovering does not take focus;
  `Enter` / `Space` on the trigger opens it for the keyboard and moves focus in, and a touch tap toggles it. `Manual` ignores
  the trigger (`IsOpen` / `ShowAt`). `HasShadow="False"` drops the popup's floating shadow, which stayed visible around a
  `PopoverSurface` made transparent by a style. Defaults (`Click`, shadow on) are unchanged. New enum `PopoverTriggerMode`.
- **`ButtonVariant.Text`** ([#101](https://github.com/AIDotNet/TKCode.Arc/issues/101)): a button that is only its content,
  with no fill, border, padding or minimum height (`Size` does not apply). Secondary text at rest, foreground on hover,
  dimmed while pressed, muted when disabled. Use it for icon and label-only actions where `Ghost` still adds a hover
  fill and padding.
- **`ThumbDiameter` and `TrackThickness` on `Slider`, `ElasticSlider` and `RangeHistogramSlider`**
  ([#101](https://github.com/AIDotNet/TKCode.Arc/issues/101)): size the thumbs and the track of one slider from the
  control or a style. The theme still fills the default from the control's token; the value used to sit on the template's
  rail as a local value, which no style could override.
- **`Size` on `Combobox`, `MultiSelect`, `TreeSelect` and `Cascader`** ([#115](https://github.com/AIDotNet/TKCode.Arc/issues/115)):
  the same `ControlSize` as `Select`, `Input` and `DatePicker` (Small 36, Medium 44 default, Large 50). Their trigger height
  was fixed at 44, so a row of fields set to `Height="36"` overflowed the slot and their text sat about 4px below a
  neighbouring `TextBlock`. Use `Size="Small"` for 36px rows instead of `Height`. Existing layouts are unchanged (the default stays Medium).

### Changed

- **The gallery moved to [AIDotNet/ArcGallery](https://github.com/AIDotNet/ArcGallery)**: the docs site, the demos, the
  screenshots, the desktop and browser hosts, `tools/docshots` and the tests that go through the demos left this
  repository. The packages are unchanged. The gallery builds against a checkout of this repository next to it
  (`ArcRoot`), and its releases carry the same version tags.

### Fixed

- **`Slider` without a label and without a readout no longer keeps its header row**
  ([#101](https://github.com/AIDotNet/TKCode.Arc/issues/101)): with `IsValueVisible="False"` and no `Label`, the empty
  header still took its line height above the control row, so the slider sat off the vertical centre of a toolbar or
  table cell. The row now leaves the layout (`:headerless`), and the slider is as tall as its control row.

## 1.1.0-preview.5 - 2026-11-12

The Docks and tabs group of `TKCode.Arc.Special` is rebuilt (`OrbitMenu`, `LiquidTabBar`, `ShareSheet`, `ActionMorph`
and `MorphNav` change their API, with migrations below; `ToolDock` is new), `AvatarUpload` moves to the Editors group,
and feedback from apps (#107–#112) adds `WindowCaptionButtons`, settings page options, content and media tokens and
automatic sizing for `WaterfallPanel` and `TilePanel`. There are breaking changes from 1.1.0-preview.4 in those five
Special controls only. This version was not published to NuGet; its changes first ship in 1.1.0-preview.6.

### Added

- **`Drawer` full screen, custom header, grabber and size** ([#116](https://github.com/AIDotNet/TKCode.Arc/issues/116)):
  `IsFullScreen` fills the window along the panel's axis and drops the corner radius, hairline and gutter; `ShowHeader`
  hides the whole header and `HeaderContent` replaces its title row with your own content; `ShowGrabber` shows or hides
  the grabber (default `null`: bottom drawers only); `PanelCornerRadius` overrides the theme radius (`0` for square
  corners); `PanelSize`, `PanelMaxHeight` and `PanelHeight` set the size on the drawer itself. Defaults are unchanged.
  With a hidden or replaced header the default close button is gone too, so give the person another way to close.
- **`WaterfallPanel` and `TilePanel` lay out items of one template by themselves**
  ([#112](https://github.com/AIDotNet/TKCode.Arc/issues/112), from [#86](https://github.com/AIDotNet/TKCode.Arc/issues/86)):
  `WaterfallPanel.ItemSizing="Varied"` gives each child a height (a width in rows) between `MinItemSize` and `MaxItemSize`
  instead of measuring its content, so cards built from one template still form a masonry wall; an unset bound follows
  the lane size. `TilePanel.IsAutoSpan` gives children that set no span 1×1, 1×2, 2×1 or 2×2, placed at the first free
  cell and keeping larger tiles apart; with `IsAutoFill` and `Rows` set, the automatic tiles are sized to cover the
  whole `Columns` × `Rows` grid. Both panels pick sizes from the child's index and a new `Seed` property, never from
  random values during layout: the same items, seed and grid always give the same result, and resizing never reshuffles
  it. The defaults (`Content` sizing, auto span off) keep today's layouts.
- **`InlineEdit.ReserveActionSpace`** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): `False` drops the
  66 px a single line keeps after its text for the save and cancel buttons, so the box hugs its text and a tag or badge
  can follow the name. At rest nothing is drawn past the frame (no pencil hint, saving spinner or result mark); while
  editing the buttons overlay what follows and the control draws above its later siblings in the same panel. The
  reserve does not come back while editing, so neither the text nor the tag jumps when the buttons appear. A multiline
  field keeps its 38 px. The default (`True`) is unchanged.
- **Content-width and media tokens** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)):
  `ContentMaxWidthSM` / `MD` / `LG` / `XL` (640 / 760 / 880 / 1120) cap a page's content column (a reading column or
  a single form, a settings page, a document page, full-width sections), and `MediaSizeSM` / `MD` / `LG` / `XL`
  (64 / 128 / 192 / 256) size square media (a thumbnail in a row, a card preview, a QR code or cover art, a large image
  preview). Use them as `{arc:ArcDesignTokenResource ContentMaxWidthMD}` and override them like any ArcDesign token.
  They are appended to `ArcDesignTokenKind`, so the existing members keep their numbers.
- **`AvatarSize.LargePlus`** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): a 64 px avatar between
  `Large` (48) and `XLarge` (88), with `TypeLG` initials and a 13 px status dot set 2 px in from the corner. It is
  appended to the enum, so the existing members keep their values; `AvatarGroup` draws it as `Large`.
- **`SettingsSection.BadgeTone`** ([#109](https://github.com/AIDotNet/TKCode.Arc/issues/109), `TKCode.Arc.Blocks`):
  colors the section's navigation badge with a `BadgeTone` (`Warning` for "Needs attention", `Danger` for a failed
  check). `Neutral`, the default, keeps today's look.
- **`SettingsRow.Details` and `SettingsRow.Leading`** ([#109](https://github.com/AIDotNet/TKCode.Arc/issues/109),
  `TKCode.Arc.Blocks`): `Details` takes any content under the description, such as a status line, an error or a row of
  tags (text is small and muted). `Leading` takes any content in place of the icon tile, such as an `Avatar`; it keeps
  its own size and `LabelWidth` includes it. `Icon` is unchanged.
- **`SettingsPage.SelectedValue`** ([#109](https://github.com/AIDotNet/TKCode.Arc/issues/109), `TKCode.Arc.Blocks`):
  the new `SettingsSection.Value` identifies a section (an enum member or a route key), and the page's two-way
  `SelectedValue` is the selected section's `Value`, so the shown section binds to a view model property. Setting
  `SelectedValue` selects the matching section. A section without a `Value` reports itself, as before;
  `SelectedValueBinding` reads the value some other way.
- **Public item containers for `RadioGroup`, `RadioCards` and `ToggleGroup`**
  ([#109](https://github.com/AIDotNet/TKCode.Arc/issues/109)): `RadioGroupItem`, `RadioCard` and `ToggleGroupItem` (and
  their base `TogglesItem`, which only the library derives from) are public. Data-bound items work like Avalonia's
  `ListBoxItem`: a style on `arc|RadioGroupItem` or the group's `ItemContainerTheme` can bind an item's `Description`,
  `Icon`, `Meta`, `IsEnabled` and `AutomationProperties.Name`, so items no longer have to be `RadioOption` or
  `ToggleGroupOption` to get them. Each container has its own token (`RadioGroupItem.MinRowHeight`,
  `RadioCard.GlyphSize`, and `ToggleGroupItem.PressScale`, `PressDownDuration` and `PressUpDuration` for the press that
  was fixed before); the defaults keep today's look, and the existing `RadioGroup`, `RadioCards` and `ToggleGroup` tokens
  are unchanged.
- **`WindowCaptionButtons`** ([#107](https://github.com/AIDotNet/TKCode.Arc/issues/107)): minimize, maximize /
  restore and close as a control of their own, for a window whose content reaches the top (an `ArcWindow` with
  `IsTitleBarVisible="False"`). Put them anywhere in your own header: they drive the window they are in, show restore
  while it is maximized, follow `CanResize`, `CanMaximize` and `CanMinimize`, carry the system roles while they drive
  it (Snap Layouts on Windows 11), and keep the localized tooltips. `ShowMinimizeButton`, `ShowMaximizeButton` and
  `ShowCloseButton` hide a button, and `IsPreview` draws them without driving the window. `TitleBar` now draws its
  caption buttons with this control and gives up their roles while `CaptionButtons` is `System` or `None`, so the
  window keeps one set.
- **`PageHeader.IsTitleBar`** ([#107](https://github.com/AIDotNet/TKCode.Arc/issues/107), `TKCode.Arc.Blocks`):
  `True` makes the header, never the body, the window's title bar: dragging its empty part, title or description
  moves the window and a double click maximizes it, while the breadcrumbs, the compact title, the actions, the meta
  row and the tabs keep their clicks. On Windows the header is the system caption and those parts are user content.
  `False` (the default) changes nothing.
- **`ArcOverlayHost` in apps** ([#107](https://github.com/AIDotNet/TKCode.Arc/issues/107), `TKCode.Arc.Core`): the
  docs no longer say an app does not need it. Put the app's content in a host and the title bar beside it, and a
  dialog, drawer or sheet opened from the content covers the host only, never the title bar and its caption buttons
  (Window caption buttons page).
- **`AvatarUpload` checks files by their first bytes and saves encoded pictures**: the type of a picked, dropped or loaded
  file is decided from its first bytes before its name (a PDF renamed to `.png` is refused, a photo with an odd name is
  not), after the size check, and a read stops at `MaxFileSize` even when the stream cannot say how long it is. New
  `Accept` narrows the types (MIME types, `image/*` or extensions) and the picker follows it; `LoadAsync(byte[], name)`
  takes a pasted image or a camera capture. `AvatarUploadRequest` gains `Bytes`, `ContentType`, `SuggestedFileName` and
  `OpenStream()`: the saved square picture encoded by the new `OutputFormat` (`Auto` keeps a PNG, and a picture of unknown type, as PNG and saves
  other pictures as JPEG; `Png`, `Jpeg`) and `JpegQuality` (92), a JPEG on white. `DisplayName` shows initials while there is no
  picture, `AllowRemove` hides the Remove button, results and progress in quarters are announced through a live region, and
  a drag past an edge of the framing area resists and springs back (the saved crop never includes the stretch). Defaults
  are unchanged. Docs add the sample-photos and failures examples.

- **`ToolDock`** (`TKCode.Arc.Special`, Docks and tabs): a floating dock of tools or modes for canvas-style editors.
  The chosen tool sits on a tint that springs over from the last one, a name and key-hint label glides over the tool under the mouse or keyboard focus
  (never for touch), a group (`ToolDockItem.Items`) grows a tray of its members out of the dock inside one hairline
  outline, badges roll their count and leave at 0, and `CanReorder` lets people move tools by drag or Alt+Left/Right
  (`Reordered`). `SelectedValue` is two-way and `ItemChosen` reports every pick; the dock is one tab stop with the
  toolbar keyboard model.

### Changed

- **`TilePanel.IsAutoFill` also fills holes from the side and from below** ([#112](https://github.com/AIDotNet/TKCode.Arc/issues/112)):
  after tiles grow right and down, every hole still empty is offered to the tiles around it, so a neighbour on the
  right or below can grow over it too. Tiles still never move, overlap or shrink, and the span limits still hold.
- **`AvatarUpload` moved from `TKCode.Arc.Special` to `TKCode.Arc`** (Editors group, between `SignaturePad` and
  `FileDropzone` in the gallery): the namespace, the class and its API are unchanged, so code compiles as before, and
  `UseArcControls()` now registers it (`UseArcSpecial()` no longer does). Its docs page moved from Special › Inputs to
  Components › Editors.
- **Special › Navigation is now "Docks and tabs"** in the gallery, listed as Share sheet, Action morph, Morph nav,
  Tool dock, Liquid tab bar and Orbit menu, and `MagnifyDock` moved there from Playful. Source folders, namespaces and
  slugs are unchanged.
- **Breaking: `OrbitMenu` is a press-drag-release menu.** Pressing the trigger opens the arc; dragging toward an action
  and letting go fires it (heading toward an action is enough once the pointer is a little way out from the button),
  and a tap keeps the arc open for hover and click. A lens glides under the target, actions close to the pointer are
  drawn to it, the button's mark turns from three dots into a cross and, once an action runs, into a tick, and a pill
  names the target, says `CancelText` when the pointer is away from every action, then shows the action's
  `DoneText` for 1.4 s, announced when `Announces` is on. New: `Direction`, `Spread`, `CancelText`, `Announces`,
  `OrbitMenuAction.DoneText` and `Tone` (`OrbitMenuActionTone.Danger`), `OrbitMenuActionEventArgs.Item`. Migration:
  `StartAngle` / `SweepAngle` are replaced by `Direction` (the middle of the arc) and `Spread` (its width; the old
  default is `Direction="-90" Spread="180"`); `Glyph`, `ClosesOnInvoke` and `OrbitMenuAction.FocusRingBrush` are
  removed (the arc always folds and confirms, handle `ActionInvoked`; keyboard focus shows as the lens); `Radius`
  defaults to 104; the trigger is 56 px and actions 46 px; actions no longer have tooltips.
- **Breaking: `LiquidTabBar` selects with a lens.** The selection is a pill that travels to the chosen tab, taking its
  width on the way without stretching, and draws what it covers in reverse colors, so outline glyphs turn solid
  (`ActiveGlyph` to draw another); the old tab's label disappears right away and the new one appears when the lens gets
  there; the lens tips toward a hovered tab and can be dragged or flicked. New: `Labels` (`Active`, `Always`, `None`), `LensBackground`, `LensForeground`, and on
  `LiquidTabBarItem` `Value`, `Label`, `Glyph`, `ActiveGlyph`, `Badge` (its digits roll when it changes) and `BadgeLabel`. Migration:
  `Viscosity` is removed; give each item a `Glyph` and a `Label` (items without a glyph are text tabs);
  `SelectedValue` reports the item's `Value`; the mouse selects on release; Up and Down no longer move the selection;
  set `LensBackground` / `LensForeground` to `Accent` / `AccentForeground` to keep the accent lens; `ItemsPanel`,
  `Padding` and `CornerRadius` are no longer used.
- **Breaking: `ShareSheet` grows from its own button into a sharing panel.** One shape springs from the button into
  a panel with the item's title, its link and Copy, an access-level list, channel buttons with pending, done and failed
  states (`ChannelHandler`), and recent people whose avatars fly into a "Send to" row; Send runs `SendHandler`, shows an
  error and leaves the panel as it was if that fails, and on success shrinks to a confirmation card with Undo. Up to 520 px wide the panel
  rises from the bottom over a dimmed page and drags down to close (`SheetOnPhones`), and `Align` picks the edge that stays put. Migration:
  the trigger is no longer `Content` (set `Label` and `Glyph`); `ShowAt`, `Presentation`, `Subtitle`, `Actions`,
  `ActionInvoked`, `Shared`, `ClosesOnShare` and the header and copy label properties are removed (use `Title`,
  `Labels`, `Channels` with `ChannelHandler`, and `SendHandler` or `Sent`); `People` holds `ShareSheetPerson`;
  `LinkCopied` passes `ShareSheetLinkCopiedEventArgs`.
- **Breaking: `ActionMorph` goes from a button to a menu, a form and a check.** The 56 px button grows into a
  short menu of things to create (rows with a description and a letter shortcut, a gliding highlight), then into the picked action's
  form (one-line or multiline field, optional choices, submit with Enter or Ctrl/⌘+Enter), and folds back into the
  button with a drawn check; the plus returns after `ResetAfter` (1.6 s). `SubmitHandler` (or `Submitted`) saves, an
  empty submit shakes, a failed one keeps the draft with an error, each action remembers its unsent text, and `Corner` picks the
  way the surface grows. Migration: describe each panel as an `ActionMorphAction` in `Actions` (`Title`,
  `Placeholder`, `IsMultiline`, `Choices`, `SubmitLabel`, `SuccessLabel`, `EmptyHint`) instead of content; `Glyph`,
  `Variant`, `CollapsesOnOutsidePress`, `ShowsCloseButton` and `ActionMorph.Closes` are removed; the control takes
  56 × 56 in the layout and draws its surface over its neighbours, so place it last in a `Panel` at a corner.
- **Breaking: `MorphNav` is a site navigation bar.** One surface holds the brand, the items with a gliding highlight,
  search and one primary action; an item with links grows the bar into its panel (links in one or two columns, an
  optional feature such as `MorphNavStory` and a footer), a neighbour's panel slides in from its side, hover opens after
  60 ms and closes after 180 ms, search opens from the bar itself (suggestions on an empty query, at most six ranked
  results), `IsCompact` tightens the bar, and when the nav is narrower than `CollapseBelow` (720 px) the items collapse
  into a single Menu item. Migration:
  `MorphNavSection` is `MorphNavItem` (`Header` → `Label`, plus a `Value`); `MorphNavLink.Text` / `Glyph` / `Tag` are
  `Label` / `Icon` / `Href`; `Title` / `Mark` are `BrandName` / `BrandMark`; `CurrentLink` is `Current` (an item's
  `Value`); `LinkInvoked` is `Navigate` (`MorphNavNavigateEventArgs`); `IsOpen`, `Open()`, `Close()` and `Toggle()` are
  `Open(value)`, `ClosePanel()` and `OpenValue`; the nav's `Footer` moves to `MorphNavItem.Footer`; `PanelWidth` and
  `CloseLabel` are removed.

### Fixed

- **Avatar status dot size** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): the dot now follows the
  avatar's size as documented (8 px with a 1.5 px ring at `Small`, 10 px at `Medium`, 12 px at `Large`, 14 px at
  `XLarge`), and the Busy bar spans the dot at every size. Before, every avatar drew the 10 px medium dot: the old
  template's local values hid the size styles.
- **`InlineEdit` multiline reserve** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): a multiline field
  now keeps 38 px for its stacked save and cancel buttons, as documented, instead of 66 px, so its text wraps 28 px
  later. The template's own padding had hidden the multiline style.
- **`OrbitMenu` first opening**: the first time the menu opened, the actions showed at their places on the arc for a
  moment, dropped back into the trigger and fanned out again; they now leave the trigger once.

## 1.1.0-preview.4 - 2026-11-11

Feedback from apps moving to Arc (#102–#110): new options on `PageHeader`, `Dialog`, `CommandPalette`, `Avatar`,
`EmptyState`, `InlineEdit`, `CodeBlock` and `Tooltip`, and fixes to `Table`, `ToggleGroup`, `SettingsGroup`, Mobile
`ListGroup`, modal overlays, `Gauge` and `ArcWindow`. There are no breaking changes from 1.1.0-preview.3. Install it
with `--version 1.1.0-preview.4` (or `--prerelease`).

### Added

- **`PageHeader` for settings pages and side panes** ([#108](https://github.com/AIDotNet/TKCode.Arc/issues/108),
  `TKCode.Arc.Blocks`): `IsHeaderOnly="True"` shows only the header, with no tabs, rule or scrolling body, as a title
  and action bar on top of a page; `Size="Small"` is a compact header (a `TypeXL` title and tighter space around it);
  `PageHeaderAction.IsVisible="False"` hides an action's button and menu row instead of dimming them.
- **`Dialog.ShowHeader`** ([#108](https://github.com/AIDotNet/TKCode.Arc/issues/108)): `False` hides the title row
  (title, description, close button and rule) for a dialog that brings its own heading. `Title` stays the accessible
  name.
- **`CommandPalette` with results from the app** ([#108](https://github.com/AIDotNet/TKCode.Arc/issues/108),
  `TKCode.Arc.Blocks`): `IsFilteringEnabled="False"` on the palette or the dialog lists `ItemsSource` as given, for
  apps that filter and rank results themselves. `CommandPaletteDialog` now has `Query` (two-way) and `ActiveItem`,
  readable before the dialog first opens. A query set from code leaves the caret at its end.
- **More avatar presence** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): `AvatarStatus` gains `Busy`
  (danger color with a bar across the dot), `Away` (warning color) and `Connecting` (a hollow ring that breathes in
  opacity and rests with motion off). Each status is part of the avatar's accessible name.
- **`EmptyState.Size`** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): `Small` is a compact empty state
  for list panes and cards (a 32 px icon block, 16 px above and below, tighter gaps) at every window width.
- **`InlineEdit.Labels`** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): an `InlineEditLabels` object
  localizes everything a screen reader hears: the "Saving …" and "… saved" announcements, the save and cancel button
  names and the help text. The English defaults are unchanged.
- **Diff coloring in code** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): `CodeBlock`, Markdown fences
  and the rich text editor's code blocks with the `diff` or `patch` language color added lines in the success color,
  removed lines in the danger color and the file and hunk headers in the secondary text color. Before, those lines
  borrowed the number and string colors. `text` and `plaintext` are documented as plain text.
- **`Tooltip.ShowOnDisabled`** ([#110](https://github.com/AIDotNet/TKCode.Arc/issues/110)): shows a tooltip over a
  disabled control, for example to say why a button cannot be used. A disabled control gets no pointer input, so the
  tooltip follows the pointer over its bounds. The Tooltip docs said this already worked; it did not.

### Fixed

- **`Gauge` on a small ring**: the number now scales with the ring (`Type3XL` at the largest size), so it stays
  inside a small dial, and its ink, not its line box, sits on the ring's center, so it no longer rides high.
- **`ArcWindow` top edge on Windows** ([#102](https://github.com/AIDotNet/TKCode.Arc/issues/102)): DWM draws no
  frame line on the top edge of a window whose client area extends into the title bar, so the window now draws it in the
  `Border` color while it is in its normal state on Windows (`:top-edge` pseudo-class). All four edges match; a style on
  `ArcWindow:top-edge /template/ Border#PART_Root` can remove it.
- **Table after a source change without layout** ([#103](https://github.com/AIDotNet/TKCode.Arc/issues/103)): a
  `Table` whose `ItemsSource` changed while it was hidden or off the visual tree no longer throws
  `ArgumentOutOfRangeException` when the theme changes (for example when the page is shown again). Rows wait for the
  next layout before they read the new source.
- **`ListGroup` with a `ListItem` template** ([#104](https://github.com/AIDotNet/TKCode.Arc/issues/104),
  `TKCode.Arc.Mobile`): when the `ItemTemplate`'s root is an `arcm:ListItem`, that row is the container instead of
  being wrapped in a second row, so `Title`, `Subtitle`, `Command` and the other row properties can be bound in the
  template.
- **`ToggleGroup` with a custom `SelectedValueBinding`** ([#105](https://github.com/AIDotNet/TKCode.Arc/issues/105)):
  `SelectedValues`, `SelectedValue` and the `ValueChanged` event report the value the binding selects, not the item,
  and a two-way bound `SelectedValue` is no longer overwritten when the group is shown.
- **`SettingsGroup` rows from `ItemsSource`** ([#106](https://github.com/AIDotNet/TKCode.Arc/issues/106),
  `TKCode.Arc.Blocks`): the first generated row no longer draws a hairline above it, and a `ColumnSpan` set on a
  templated row applies on the first layout.
- **Modal content in the logical tree** ([#108](https://github.com/AIDotNet/TKCode.Arc/issues/108)): the content of a
  `Dialog`, `Drawer` or `BottomSheet` appears once in `GetLogicalDescendants()`, under the overlay, instead of twice.

## 1.1.0-preview.3 - 2026-11-10

A performance release: apps can cap how often continuous loops repaint. There are no breaking changes from
1.1.0-preview.2. Install it with `--version 1.1.0-preview.3` (or `--prerelease`).

### Added

- **`ArcMotion.MaxFrameRate`** (`TKCode.Arc.Core`): an inherited attached property that caps how many times a second
  every `LiveLoop` under an element steps (mascots, skeleton pulses, shimmers, live dots). Each step gets the time since
  the last one, so the motion keeps its speed, and skipped frames draw nothing. The default, 0, steps on every frame, as
  before. Set it on a small always-on window, e.g. `arc:ArcMotion.MaxFrameRate="24"`, to stop slow decorative motion
  from repainting the window at the display's full rate.

## 1.1.0-preview.2 - 2026-11-10

A fix for NativeAOT: apps that use `Sidebar` publish without trim warnings. There are no breaking changes from
1.1.0-preview.1. Install it with `--version 1.1.0-preview.2` (or `--prerelease`).

### Fixed

- **Sidebar under NativeAOT** ([#100](https://github.com/AIDotNet/TKCode.Arc/issues/100)): `TKCode.Arc.Blocks` no
  longer produces trim analysis warnings (IL2026 / IL3053) when an app uses `Sidebar`. New `LabelMemberBinding`,
  `KeyMemberBinding`, `IconMemberBinding`, `BadgeMemberBinding`, `IsEnabledMemberBinding` and `ChildrenMemberBinding`
  map `ItemsSource` data with compiled bindings, e.g.
  `LabelMemberBinding="{Binding Title, DataType={x:Type local:MenuNode}}"`.
  The string `*Member` paths keep working but resolve with reflection; trimmed and NativeAOT apps should move to the
  `*MemberBinding` properties.

## 1.1.0-preview.1 - 2026-11-10

The first preview of 1.1.0: TreeSelect, Sticky, Rating, BackToTop and new sliders in `TKCode.Arc`, glass, navigation, photo and data components in `TKCode.Arc.Special`, 58 new blocks, the video packages on NuGet, and Avalonia updates within version 12 without a new Arc release. There are no breaking changes from 1.0.0. Install it with `--version 1.1.0-preview.1` (or `--prerelease`); the API added in this version may still change before 1.1.0.

### Added

- `TKCode.Arc.Video`, `TKCode.Arc.Video.Native` and `TKCode.Arc.Video.Browser` are published to NuGet: `VideoPlayer` and `VideoSurface` over Media Foundation, AVFoundation or GStreamer on desktop and the browser's video element in WebAssembly (`UseArcVideo()`, `ArcVideoNative.Use()`, `ArcVideoBrowser.UseAsync()`).
- `TreeSelect`: a select field over a tree that picks one node or checks several, with three-state checkboxes that check whole branches, a `CheckStrategy` for what is reported (leaves, parents or all), a search typed in the field that keeps the path to every match, chips, and virtualized rows for thousands of nodes (#80).
- `Sticky`: attached properties that keep any element of a scrolling page at the top once it scrolls there, like CSS `position: sticky`, with an offset, an `IsStuck` state to style and a `StuckChanged` event; it never leaves its parent, so group headers push each other away (#84).
- `Rating`: a row of stars for a score, with half stars, clearing, a read-only display, a rolling word for the value and custom shapes (`Icon`, `EmptyIcon`).
- `ToggleGroup` and `SlotText`: a flat row of toggle buttons, with one gliding fill in single mode and per-option fills that join between pressed neighbours in multiple mode; and text and numbers that spin into their new value on staggered reels.
- `RangeHistogramSlider` and `RulerSlider`: a two-thumb range over a histogram of the data, with lit bars cut at each thumb and release snapping to bar edges; and a tape of ticks under a fixed needle, with flick momentum, tick snapping, rubber-banded ends and a rolling readout.
- `OnboardingChecklist`: a getting started checklist with a progress ring and rolling count, steps that run an async action or are checked by hand, inline errors with retry, a completed group that reopens steps and a hideable body.
- Blocks `HeroSection`, `FaqSection`, `ContactSection` and `StatsBand`: three SaaS heroes over a mesh plus a layout for your own content; FAQs as an accordion, a topic rail or a search that highlights matches; a validated contact form with channels and offices; and headline numbers that count up with a small proving picture.
- Blocks `BlogGrid`, `ComparisonTable`, `ChangelogFeed` and `LogoMarquee`: a blog index with a filter, pagination and an in-place reader; an us versus them table with a pinned header and a stacked phone view; release notes to filter and open in place; and a continuously moving row of marks with a pause control.
- `TKCode.Arc.Special` gains components designed independently from their names alone (no Arc Pro pages, docs, source or assets were used), in new groups:
  - Glass: `GlassCard`, `GlassMenu`, `GlassSegmented` and `GlassTabBar`, frosted surfaces that blur a chosen backdrop (`arc:GlassBackdrop.Source`), with opaque fallbacks under reduced transparency.
  - Navigation: `MorphNav`, `LiquidTabBar`, `OrbitMenu`, `ActionMorph` and `ShareSheet`.
  - Photos: `ProductGallery`, `LightboxGallery`, `PhotoGrid` and `CoverFlow`.
  - Data: `BookingPill`, `ActivityRings`, `TimeDial` and `DateReel`; Widgets: `KeycapKeyboard`.
  - Inputs: `EmojiPicker` (Unicode 16.0 emoji with CLDR names), `AvatarUpload`, `ConfirmPopover` and `UndoToast`.
  - Publishing: `MegaMenuMorph`, `TocProgress` and `ShareAccess`.
  - The explainers `DnsResolution`, `ModelTraining` and `BranchGraph`.
  - Playful and Cursor: `SandText`, `TypewriterTerminal`, `PrizeWheel`, `MagnifyDock` and `ImageTrail`.
- `SplitBar` (Charts), `MetricTicker` (Cards) and `PresenceStack` (Avatars) in `TKCode.Arc`, designed the same independent way, in the groups where Arc lists them.
- `TKCode.Arc.Blocks` gains blocks designed the same independent way:
  - AI: `AgentRun`, `ResearchRun`, `AiInlineEdit`, `AgentTasks`, `AgentApprovals`, `AgentRoutines`, `AgentOrchestrator`, `AgentBuilder`, `AgentGallery`, `McpServers`, `KnowledgeBase`, `EvalSuite`, `AiInsightCard`, `AiFeatureLaunch`, `AiSearchBar`, `AiSetupWizard`, `CatchUp` and `SmartScheduler`.
  - Support and content: `SupportConversation`, `SupportWidget`, `InboxTriage`, `FeedbackBoard`, `HelpCenter`, `FeatureVoting` and `ActivityFeed`.
  - Commerce and finance: `WalletCard`, `SpendAlert`, `InvoiceStudio`, `DeliveryTracker`, `ProductListing`, `ProductDetail` and `SeatMap`.
  - Analytics, people and projects: `CallInsights`, `LeadScoring`, `AccountHealth`, `GoalTracker`, `PivotBuilder` and `TaskBreakdown`.
  - Marketing: `HeroSignup`, `TeamShowcase`, `StudioPerspectives`, `ScrollStory`, `SpotlightGrid` and `FeatureBento`.
  - App shell, auth and settings: `DocsSidebar`, `InboxSidebar`, `SelectionToolbar`, `TwoFactorSetup` (with a QR encoder and TOTP check of its own), `OnboardingSurvey` and `MagicLinkSignIn`.
- `BackToTop` (issue #67): a round button that appears once a list, log or feed has scrolled past a threshold and smoothly scrolls it back to the top, placed over the container yourself or added to a corner of its viewport with `arc:BackToTop.IsAttached`.
- `Sidebar.ExpandedWidth` (Blocks): the width of the open sidebar (default 240), which the collapse springs from and back to ([#92](https://github.com/AIDotNet/TKCode.Arc/issues/92)).

### Changed

- `GhostMascot`, `CubeMascot`, `AiMascot`, `LiquidTabBar`, `AiSpark` and `RadarChart` allocate far less per frame and look the same: moving paths are rebuilt once per drawn frame instead of being edited point by point (a ghost's frame step went from about 6 KB to none, a cube's from about 10 KB to none), their brushes and pens are immutable, and an `AiMascot` resting in the error state redraws only when it blinks.

### Fixed

- The packages no longer pin Avalonia to one exact version ([#97](https://github.com/AIDotNet/TKCode.Arc/issues/97)): they depend on Avalonia 12.1.5 or any later 12.x release (`[12.1.5, 13.0.0)`), so an app can update Avalonia within version 12 without waiting for an Arc release.
- `MegaMenuMorph` no longer opens and closes over and over while the pointer rests on a trigger: its panel's popup no longer turns on light dismiss, whose transparent layer covered the bar and took the pointer from the trigger. A press outside the bar and the panel still closes it.
- The Windows gallery app starts again on Windows 10 builds before 21H2 or without recent updates: it no longer opts in to CET shadow stacks (`CETCompat` false; #76).
- `Dialog`, `Drawer` and `BottomSheet` panels and `Tooltip` bubbles (the `ArcWindow` title bar buttons' included) no longer show dark square corners below their rounded ones ([#75](https://github.com/AIDotNet/TKCode.Arc/issues/75)): the panels clipped their own floating shadow to a rectangle, and popups in the overlay layer had it clipped by the FluentTheme or SimpleTheme popup host.
- `Table` no longer throws "Invalid Arrange rectangle" when its compact phone layout is narrower than the row's insets: hosted cells get zero width instead of a negative one.
- `ChatThread` message bubbles now follow the theme's corner style (square, scaled) instead of keeping fixed 18 and 6 px corners.
- `Sidebar` (Blocks) collapses again when it is made narrower or wider, and its header and rows lay out at its actual width, so centred header content stays centred ([#92](https://github.com/AIDotNet/TKCode.Arc/issues/92)). Set the new `ExpandedWidth` instead of `Width`: a `Width` set on the sidebar fixes it at that width.
- `Sidebar` (Blocks) built-in text follows the Arc language ([#92](https://github.com/AIDotNet/TKCode.Arc/issues/92)): the collapse button's tooltip and name, the filter placeholder, the no-matches text, the landmark name and the "unread" note now come in English, Simplified Chinese and Traditional Chinese and change with `ArcLanguage.Set`; a value set on `CollapseButtonText`, `ExpandButtonText`, `FilterPlaceholder`, `NoMatchesText`, `Label` or `UnreadText` still wins.
- `TextFilterBox` and `NumberFilterBox` no longer overlap or cut off their fields: a long label or description wraps, and in a narrow space the label moves above the fields. The operator menu names each operator next to its symbol.
- Loading indicators no longer freeze under reduced motion ([#93](https://github.com/AIDotNet/TKCode.Arc/issues/93)): `MorphLoader`, the loading spinner of `Button` and every other control that uses the Core `ArcSpinner`, the `StretchRefresh` running line, the `ChargeSession` packets and the tool, plan and generation spinners hold still and breathe in opacity (1 → 0.45 → 1 every 1.8 s, the new Core `ArcBusyPulse`), and `Skeleton` and `SkeletonMorph` keep their opacity pulse. Nothing travels, turns, scales or blurs; full motion is unchanged, and with motion off they stay still.

## 1.0.0 - 2026-11-08

The first stable release of TKCode.Arc: Arc's visual language and spring motion as native Avalonia 12 controls, with page-level blocks, a data grid, a workflow canvas, docking, a terminal, a PDF viewer and audio playback around them. It targets `net8.0`, `net10.0` and `net11.0` on Avalonia 12.1.4 (`TKCode.Arc.Terminal`: `net10.0` and `net11.0`).

### Stability

From this version on, Arc follows Semantic Versioning without a `-preview` suffix: breaking API changes come only with a new major version, and the changelog lists them. All packages are released together on one version, so keep them on the same one. Installing no longer needs `--prerelease`.

### Packages

These 21 packages are published to NuGet: `TKCode.Arc`, `TKCode.Arc.Core`, `TKCode.Arc.Foundation`, `TKCode.Arc.Fonts`, `TKCode.Arc.Icons.Lucide`, `TKCode.Arc.Blocks`, `TKCode.Arc.AdvancedCharts`, `TKCode.Arc.Special`, `TKCode.Arc.Workflow`, `TKCode.Arc.Dock`, `TKCode.Arc.Terminal`, `TKCode.Arc.Audio`, `TKCode.Arc.Audio.Native`, `TKCode.Arc.Audio.Browser`, `TKCode.Arc.Pdf`, `TKCode.Arc.Pdf.Native`, `TKCode.Arc.Pdf.Browser`, `TKCode.Arc.Themes.Pixel`, `TKCode.Arc.Themes.Corners`, `TKCode.Arc.Mobile`, `TKCode.Arc.Templates`.

### Upgrading from 0.4.0-preview.6

An API comparison of the 11 packages that also shipped in 0.4.0-preview.6 and have a `net10.0` build (`TKCode.Arc`, `.Core`, `.Foundation`, `.Blocks`, `.AdvancedCharts`, `.Special`, `.Workflow`, `.Dock`, `.Mobile`, `.Terminal`, `.Audio`) found no breaking changes. One thing can still affect you: many parts that are not always shown are no longer in the control templates and are created in code on first use. A custom `ControlTheme` or code that looks up one of those `PART_` names should handle it being absent. Remove `--prerelease` from your install commands.

### Added

- **Gallery as a product site**: the home page now introduces TKCode without showing components or projects: what it does, its size in numbers, what you can build, how it works, three commands to start, where it runs and its AI support, over a live dot field. Two new pages hold the rest: `/components` (components, blocks, effects and mobile, by tab, with a filter) and `/projects` (StreamMark, Jaunt and Spyglass); StreamMark also has `/streammark`. The top bar is now Components, Open source and Docs, with icon buttons. The sponsor banner is unchanged.
- **Gallery on the web and on the desktop**: the site says it runs in WebAssembly and that its performance does not represent the desktop app, and offers the newest release's files with the visitor's system first. The desktop app has a settings menu with Appearance, Language and About (version, update check, license, source and third-party notices), and its home page shows the update state instead of the recommendation.
- **Gallery on phones**: below 760 px the sidebar opens as a drawer, the docs pages and the home page use a phone's margins, and sections stack.
- **Special components › Playful** (`TKCode.Arc.Special`, an original design that takes Arc's Pro behaviour and motion as reference): `TicketTear`, an event ticket whose stub tears along the perforation hole by hole, following the hand, then falls away. Enter, Space or `IsTorn` finishes the tear on its own.
- **PDF** (new packages `TKCode.Arc.Pdf`, `TKCode.Arc.Pdf.Native` and `TKCode.Arc.Pdf.Browser`; issue #51): `PdfViewer` opens a PDF from a file, bytes, a stream or an address, with thumbnails and a table of contents in a sidebar, search with counts and highlights, text selection and copy, links (external ones only for `http`, `https` and `mailto`), a password form or a `PasswordRequested` event, and loading and failure states. `arc:Pdf.Source` shows only the pages in a plain `PageViewer`. PDFium renders on desktop (`ArcPdfNative.Use()`, in-process, x64 and arm64 for Windows, Linux and macOS) and pdf.js in a browser (`await ArcPdfBrowser.UseAsync()`). Without a backend a document fails with a hint; pages are never faked. Know the limits: documents without embedded Chinese, Japanese or Korean fonts depend on the machine's fonts, there is no touch drag selection, plain-text web addresses are links only with PDFium, and the Liberation fonts are not in the browser package. Docs and demos in English, 简体中文 and 繁體中文.
- **`PageViewer`** (`TKCode.Arc`, Media; issue #51): zoom, pan and page through pictures (`ItemsSource`) or pages rendered on demand (`IPageSource`), continuous or one page at a time, with fit modes, a toolbar and `PageLayer` for your own drawing and pointer input on the pages. One self-drawn surface draws only the visible pages. Docs and demos in English, 简体中文 and 繁體中文.
- **Templates** (new package `TKCode.Arc.Templates`): `dotnet new install TKCode.Arc.Templates`, then `dotnet new tkcode-arc` for a desktop app or `dotnet new tkcode-arc-xplat` for the desktop and the browser (WebAssembly). Four layouts (`--layout blank|sidebar|header|dock`) and options for MVVM with CommunityToolkit.Mvvm (`--mvvm toolkit`), dependency injection (`--di`), saved preferences (`--settings`, on by default: the appearance, the accent, the window placement and the layout's state come back on the next start), localization (`--i18n`: English, 简体中文 and 繁體中文 in `.xlf` files with a language switch; `--ui-language` picks the text's language), a headless test project (`--tests`), Arc's title bar (`--custom-titlebar`), `--framework` and `--accent`. Item templates add a page (`tkcode-arc-page`), a window (`tkcode-arc-window`), a dialog with an awaitable result (`tkcode-arc-dialog`) and an Arc-style control with its token class and theme file (`tkcode-arc-control`). Three more templates start from a finished app built from Arc's blocks, with sample data behind service interfaces, MVVM and dependency injection: `tkcode-arc-admin` (sign-in, a dashboard, a customer table with search, filters, paging and a detail drawer, team and roles, billing, settings, a command palette), `tkcode-arc-ai-chat` (a conversation list beside `AiChat` with streamed replies from a sample responder you replace with your model client, conversations kept between runs) and `tkcode-arc-devtool` (a dock layout with a file explorer, editor tabs, a property grid, build output and problems, the open files restored with the layout). Also `tkcode-arc-workflow` (a step palette, an editable workflow canvas with undo, a minimap and an inspector, a simulated run, JSON import and export), `tkcode-arc-projects` (Kanban board, Gantt timeline, week calendar, release checklist) and `tkcode-arc-analytics` (KPI drill-down, revenue, cohort retention, usage forecast, service status). `tkcode-arc-lib` starts a control library of your own: an example control with its design tokens and theme, a `Use<Name>()` registration, headless tests and a sample app, ready for `dotnet pack`. The new **Templates** guide lists them all; the Installation guide gains a “Start from a template” section.
- **`EnumSelector`** (`TKCode.Arc`, Extras; issue #56): lists the members of an enum as choices, a `RadioGroup` for a
  plain enum and `Checkbox`es for a `[Flags]` enum whose checked members combine bit by bit (composite members such as
  `ReadWrite` check their parts and show a dash when partly set, a zero member such as `None` clears the rest, and every
  integer underlying type is handled). `SelectedEnum` binds two-way; `DisplayMode` (`Auto`, `Radio`, `Check`),
  `UseDisplayNames`, `Rows` / `Columns` / spacing or a custom `ItemsPanel`, and `ItemTemplate`. The members, their
  `[Description]` / `[Display(Name)]` texts and the `[Flags]` marker come from a new Foundation generator for enums marked
  `[EnumMetadata]` (or `[assembly: EnumMetadata(typeof(...))]`), registered with `EnumTypes`, so nothing is reflected
  (AOT and trimming safe); `EnumMetadata(LanguageCatalog = ...)` takes the texts from a language catalog and follows the
  application language. New diagnostics ARCF033–ARCF037. Docs and demos in English, 简体中文 and 繁體中文.
- `FluidTabControl` and `FluidTabItem` (`TKCode.Arc`, issue #60): scroll-linked tabs. A tab list on the left or right
  beside one scroll area that stacks the content of every tab; picking a tab scrolls smoothly to its section
  (`AnimationDuration`, `EasingFunction`, `IsAnimationEnabled`), scrolling selects the tab of the section on the anchor
  line (`SnapAlignment` Top or Center), with two-way `SelectedItem` / `SelectedIndex`, header, icon and content
  templates, keyboard navigation and live add, remove and move. Docs and demos in English, 简体中文 and 繁體中文.
- **Advanced charts** (`TKCode.Arc.AdvancedCharts`): `Sunburst`, `SankeyFlow`, `FunnelChart`, `RadarChart` (issue #66: polygon grid, adjustable fill opacity), `RealtimeStream` and `RaceBarChart`. Docs and demos in English, 简体中文 and 繁體中文.
- **Layout panels** (`TKCode.Arc`, new Layout group): `WaterfallPanel` (cards of different heights flow into equal columns), `TilePanel` (start-screen tiles that span rows and columns and take the first free place) and `CyclicPanel` (a list that loops without a seam).
- **`TransferBox`**: move items between two lists, one by one, as a selection or all at once, with select all, search and the bound collections edited in place.
- **`NumberFilterBox`, `TextFilterBox`**: one filter condition each. The number box has a checkbox, an operator and a value with an optional tolerance; the text box has contains, starts with, ends with, equals, a regular expression and case sensitivity.
- **Gallery community section**: the home page and the READMEs show the QQ group's QR code and number, which can be copied.

### Changed

- **Performance across the library**: controls create parts that are not showing (focus rings, Info badge layers, select menus and more) on first use, so a form with many controls builds much less. Themes select on pseudo-classes instead of property selectors, labels painted every frame reuse a shaped `TextLayout`, tables keep shaped cell text, `TerminalView` caches rendered rows, and the motion engine, content swap, modal presence, rolling digits, palette and token lookups allocate less. These changes are meant to leave motion and appearance as they were.
- **Pictures**: `ArcImageHeader` reads a picture's size from its file header, so a picture much larger than its slot decodes straight to the slot's size.
- **`GanttTimeline`**: zooming 60 tasks allocates about 100 KB per frame instead of 1.8 MB, and rows, bars and arrows outside the view are not drawn.
- **Gallery startup in the browser**: audio and video modules load only on pages with a player, a visitor reading Chinese gets the font ahead of the first frame, API descriptions load per language when first shown, and the sidebar is built when a page first needs it.
- **Gallery**: new desktop icons, and the About page shows its preview badge only on preview builds.
- The `tkcode-arc-lib` template starts at version `0.1.0` instead of `0.1.0-preview.1`.
- Depends on Avalonia 12.1.5 and StreamMark 0.1.2.

### Fixed

- **`ThemeSwitcher`** (issue #74): the new theme no longer flashes before the transition starts. The window's snapshot now covers it from the moment the theme begins to apply, in all four variants.
- **`Tooltip`**: a control passed as the tip is shown itself, not its type name.
- **`GanttTimeline`** (#72): the chart no longer covers the toolbar and footer in a 560 high block. Scroll bars on both axes stay in step with the chart, the today line runs under the bars, arrows route correctly over one-day gaps and to folded phases, and hover highlights the row, bar and arrows.
- **`SankeyFlow`**: the list of labels that particles avoid no longer grows while the overlay repaints alone.
- **Advanced chart labels**: `RaceBarChart` labels fade instead of overlapping when a bar is passed, `SankeyFlow` particles stay off text, `RadarChart` inner rings stay visible on a muted stage, and `Sunburst` legend shares always show one decimal.
- **`InstallSnippet`**: highlighting could hang forever when its continuation never ran on the dispatcher.
- **`InkFluid`**: the simulation is paced so the UI thread can go idle.
- **Templates** (#70): fixed layout problems in the generated `admin`, `devtool`, `workflow`, `ai-chat`, `projects`, `sidebar` and `header` apps, such as clipped text, misaligned table columns and stretched top bar buttons.
- **Gallery in the browser**: Chinese input methods can compose on macOS browsers, where letters used to land in the text box and end the composition. This was checked with simulated composition, not with a real macOS input method.
- **Video** (in this repository, not on NuGet yet): Windows playback no longer stops when nothing pulls frames, such as a minimized window, and `VideoSurface` reads Media Foundation textures the right way up. `Stop`, embedded text tracks and iOS and Android backends were added.
- **`TextReveal`, `InViewTitle`**: Chinese, Japanese and Korean text wraps between characters. A title without spaces was cut off at the edge of a narrow column.
- **`dotnet new install TKCode.Arc.Templates` failed for 0.4.0-preview.6**: the package was released with its template files moved but not the `template.json` that points at them, so it could not be installed (`MV012: Source ... does not exist`). Use this version or later.
- **Lucide icons**: 32 icons whose path starts with a move followed directly by a line (`UserCog`, `FileCog`, `ServerCog`, `Coins`, `Watch`, `ZapOff`, ...) threw "Invalid double value" when first shown; the generator read `16.53.923` as one number. A test now parses every icon's path.

### Known limitations

- `TKCode.Arc.Mobile` is previewed in a desktop phone frame and is not yet verified on Android or iOS devices.
- `TKCode.Arc.Video`, `.Video.Native` and `.Video.Browser` stay in the repository and are not published to NuGet, until Windows and real devices are verified.
- `PdfViewer`: documents without embedded Chinese, Japanese or Korean fonts depend on the machine's fonts, there is no touch drag selection, plain-text web addresses are links only with PDFium, and the Liberation fonts are not in the browser package.

## 0.4.0-preview.6 - 2026-11-08

Eight Pricing blocks, a `dotnet new` template package, SettingsGroup columns and a browser-native video presentation.

### Added

- **Blocks › Pricing** (`TKCode.Arc.Blocks`): `PlanComparison` (an Arc port: plan cards with a monthly or yearly switch that rolls every price, a highlighted plan and a feature matrix) and seven original designs that take Arc's Pro behaviour as a reference: `PricingCalculator` (plan cards priced by a seat slider and a billing switch, with a recommended badge that glides to the plan that fits), `UsagePricing` (drag seats and traffic and the plan name morphs while the estimate counts to the new total), `CartDrawer` (items fly into the cart, a rolling count and a side drawer with steppers, a free-shipping bar and checkout), `CheckoutSummary` (a promo code that turns into a chip, sliding discount and tax lines, rolling totals and a pay button that walks to paid), `LiveCheckout` (a subscription checkout whose summary recalculates live and unfolds into a receipt), `SeatManager` (an avatar row, a seat meter, a stepper with prorated charges, a confirm step and invites you can resend or revoke with undo) and `CreditTopUp` (a balance with a usage chart, preset packs, a custom amount slider, auto top-up and a new balance that rolls in like an odometer). Docs and demos in English, 简体中文 and 繁體中文.
- **Templates** (new package `TKCode.Arc.Templates`): `dotnet new install TKCode.Arc.Templates`, then `dotnet new tkcode-arc` with `--layout blank|sidebar`, `--mvvm none|toolkit` (view models with CommunityToolkit.Mvvm and compiled bindings), `--settings` (on by default: the appearance, the accent, the window placement and the folded sidebar come back on the next start), `--framework` and `--accent`. Item templates add a page (`tkcode-arc-page`, optionally with a view model), a window (`tkcode-arc-window`), a dialog with an awaitable result (`tkcode-arc-dialog`) and an Arc-style control with its token class and theme file (`tkcode-arc-control`). The Installation guide gains a “Start from a template” section.
- `SettingsGroup` lays rows out in a fixed or responsive number of columns (`Columns`, `MinColumnWidth`, `ColumnSpacing`, `RowSpacing`, attached `ColumnSpan`) and shares `LabelWidth`, `ContentAlignment` and `ContentSpacing` with its rows, which can override them. Defaults keep the single-column layout.
- `VideoPlayer.BrowserPresentation="Native"` shows the browser's own video element instead of the canvas: no copies, and every format the browser plays (HLS in Safari, for example). The control bar then sits below the picture and the captions are the browser's.
- `VideoPlayer` system full screen also works in the browser (Fullscreen API), and leaving full screen through the window manager or Escape leaves the player's full screen too.

### Fixed

- Video on Linux (GStreamer): events reach .NET in the order they happened, and a full event batch drops progress events instead of state, error or end events.
- Video (native backends): loading or disposing while a frame is read on another thread no longer frees the frame under the reader, and an error of the previous media keeps its message.

## 0.4.0-preview.5 - 2026-11-08

Fourteen new Special components: Surfaces, Audio and video, and Loaders; Gallery pages open faster.

### Added

- **Special components › Surfaces** (`TKCode.Arc.Special`, original designs that take Arc's Pro behaviour and motion as
  a reference): `SheetStack` (drill-down panels that rise over one another with depth, drag down to close and become
  stacked dialogs on wide screens), `WalletStack` (payment cards in brushed metal, guilloche black, frosted glass and
  color that fan, cycle with a flick and lift out into a balance and recent activity), `ControlCenter` (quick settings
  tiles that morph into their details, a focus-session dial and rubber-band volume and text-size meters), `HoloCard`
  (a card that tilts in perspective toward the pointer under a holographic foil, glitter and glare and turns over),
  `CardToArticle` (story cards that morph into a full article and shrink back when pulled down) and `LinkUnfurl` (a
  composer that turns a pasted address into a link, shows it loading and unrolls it into a preview card that folds back
  or is removed). Docs and demos in English, 简体中文 and 繁體中文.
- **Special components › Audio and video** (`TKCode.Arc.Special`, original designs that take Arc's Pro behaviour and
  motion as a reference): `VoiceOrb` (a voice-mode sphere that breathes when idle, ripples while listening, swirls while
  thinking and pulses while speaking, with `VoiceTranscript` live captions and `VoiceControls` call controls),
  `NowPlaying` (a mini player bar that morphs into a full player with a waveform scrubber, directional artwork skips and
  pull-down to close, plus `NowPlayingLevels`) and `VoiceRecorder` (record into a live waveform, review and scrub, then
  send the take into the thread as a voice bubble). Audio levels, playback and recording are simulated and wired through
  properties and events, so the package takes no audio dependency. Docs and demos in English, 简体中文 and 繁體中文.
- **Special components › Loaders** (`TKCode.Arc.Special`, original designs that take Arc's Pro behaviour and motion as
  a reference): `StretchRefresh` (a feed you pull down by mouse, touch or wheel: rows spread apart, a line stretches
  until it is time to let go, then runs while new rows settle in), `MorphLoader` (four strokes that morph between dots,
  bars, a ring and a square on springs and fold into a check or a cross), `SkeletonMorph` with `MorphBlock` (skeletons
  that stretch into the loaded content block by block while the card eases to its new height), `BlackHole` (a delete
  transition that spirals the chosen items into a singularity while the rest of the content is lensed around it, and
  spins them back out on undo; drawn on the CPU from a snapshot of the content) and `ChargeSession` (a live charging
  card with energy flowing along the cable into the battery, a draggable charge limit, a tapering charge curve and live
  power, energy, time and cost). Docs and demos in English, 简体中文 and 繁體中文.
- `TokenTextEditor.TryGetTokenBounds` returns a token chip's bounds in another visual's coordinates.

### Fixed

- Gallery: a docs page builds its preview with the page and every other demo when it first comes into view, and a
  screenshot is fetched and decoded when it is seen (pages with many demos open in about half the time; the home
  page's live cards and exploded view were built at once although they were meant to wait). Clicking the open page's
  row keeps the page, Up / Down held down in the sidebar build only the page they stop on, and the top bar refits from
  its current level instead of trying every level on each measure.
- Gallery in the browser: a logo asked for twice at once no longer shows as initials for the rest of the session, and
  docs text and screenshots are fetched once per session.

## 0.4.0-preview.4 - 2026-11-07

Lucide icons are compiled into each app on demand: an app ships only the icons it uses.

### Changed

- **Lucide icons per app** (`TKCode.Arc.Icons.Lucide`): the package no longer carries the path data of all 2155 icons;
  its assembly drops from 655 KB to 67 KB (gzip: 130 KB to 31 KB), and an app adds about 100 to 300 bytes per icon it
  uses. A source generator shipped in the package finds the icons in C# (`LucideIconKind.Bell`) and XAML
  (`Kind="Bell"`, `{lucide:LucideGeometry Bell}`, `{x:Static lucide:LucideIconKind.Bell}`, style setters) and compiles
  only those into the project. Nothing changes for icons written like this.
- **Icons chosen at run time must be declared** (breaking): an icon that comes from a binding, from data or from
  XAML loaded at run time is declared in the project file with `<LucideIcon Include="Bell;arrow-right" />`
  (PascalCase or Lucide's own names), or every icon is compiled in with
  `<LucideIconsIncludeAll>true</LucideIconsIncludeAll>`. An icon that is not compiled in draws nothing and logs a
  warning naming the line to add; `LucideIconData.Get` returns an empty string for it. New: `LucideIconData.IsRegistered`
  and `TryGet`.

### Added

- **Video** (new packages `TKCode.Arc.Video`, `TKCode.Arc.Video.Native`, `TKCode.Arc.Video.Browser`, in the repository and not yet on NuGet; `UseArcVideo()`):
  `VideoPlayer` plays a video with Arc controls over the picture (seek bar with buffered range, chapters and hover
  time, volume, speed, captions menu, full screen, auto-hiding bar, keyboard shortcuts, screen-reader value texts) and
  draws WebVTT / SRT captions itself; `VideoSurface` shows the picture alone. Frames are drawn inside the composition
  tree, so controls, rounded corners and transforms work over the video; on macOS and Windows they arrive as GPU
  images without a copy. Decoding uses the system player (Media Foundation, AVFoundation, GStreamer; `ArcVideoNative.Use()`)
  or an HTML video element in the browser (`ArcVideoBrowser.UseAsync()`); no codecs ship with the app. Without a backend
  the player shows a test picture. Built-in text in en-US, zh-CN and zh-TW. New gallery group "Video".
- **Build warnings for Lucide icons**: `ARCL002` marks each place where XAML binds `LucideIcon.Kind` (attribute,
  property element or style setter) while the project declares no icons, since the generator cannot see which icons a
  binding shows; `ARCL001` reports a `<LucideIcon Include>` name that is not a Lucide icon. Declaring icons or setting
  `LucideIconsIncludeAll` ends `ARCL002`; `<NoWarn>ARCL002</NoWarn>` silences it.
- **Core: `ArcViewportHost` and the window-sized `ArcViewport`**: a region that acts as the window for what it holds, for
  narrow-viewport previews (a phone outline in a docs page or a design tool). Modals opened inside mount on it (it is an
  `ArcOverlayHost`), and anchored popups flip and slide to stay within it. `ArcViewport.GetSize`, `GetBounds`, `Observe`
  and `IsCompact` report the nearest host's size, or the window's client size when there is none; `ArcViewport.CompactWidth`
  (640 by default) is the width below which a viewport counts as compact.
- **Gallery: Mobile preview and Fullscreen**: every component page's Preview has a Fit / Mobile switch. Mobile moves the
  running demo onto a phone whose 390 × 844 viewport is its window, keeping its state and focus; the outline morphs from
  the stage. The Fullscreen button grows the Preview over the whole window (Escape closes it), with the phone fitted to
  the window's height in Mobile.

- **Core: `ArcShrinkRow`**: a horizontal row like a horizontal `StackPanel` whose one marked child
  (`ArcShrinkRow.IsShrinkable`) gets only the width left by the others, so its text can end with an ellipsis or wrap.

### Fixed

- **Controls inside a viewport host or a zoomed area**: menus, pickers, toasts, cookie banners, the user menu's sheet and
  the AppShell and AI blocks now size and place themselves by their viewport (`ArcViewport`) instead of the window, so
  a phone-sized `ArcViewportHost` gets the phone's behavior (the user menu becomes a sheet across it, toasts hang from
  its bottom edge). Placement in a zoomed area (`ArcZoom.Scale`) compares window distances and panel sizes in the same
  units: the color, date range, morph select and phone input panels no longer trim their shadow or shift too early.
- **Text in rows at narrow widths**: titles, names and notes next to an icon or a badge in about 25 components
  (DataGrid headers, Dock tabs, the title bar, Sidebar, Kanban, team and AI blocks) now end with an ellipsis or wrap
  instead of being cut off; they sat in horizontal stacks, which never let their trimming or wrapping apply. The meeting
  summary credit, the LLM cost note and the uptime summary wrap or trim as well. Budget variance moves its period switch
  under the title when stacked, and segment switches no longer cut a label wider than an equal share.
- **GanttTimeline follows the Corners presets**: its frame, zoom switch and pill radii come from the radius steps; the
  `FrameRadius`, `SwitchRadius`, `SwitchButtonRadius` and `PillRadius` tokens are removed.

## 0.4.0-preview.3 - 2026-11-06

GanttTimeline for planning projects, `Sidebar` rows built from your own data, and fixes for the markup extensions and the ArcWindow demos.

### Added

- **GanttTimeline** (Blocks › Projects): a project timeline of phases and tasks on a calendar. Drag a bar to move it or an end to resize it (snapping to whole days, with undo and reset), dependency arrows turn red when a task starts before one it depends on has ended, phases fold into one summary bar, `Zoom` switches between day, week and month, and a today line marks where the plan stands. Edits are reported through `TasksChanged`. Keyboard: arrows move between bars, Alt+arrows move a task, Alt+Shift+arrows change its end. Bars spring to their snapped day; reduced motion jumps instead.
- **Sidebar `ItemsSource`**: builds the rows from your own data (a permission list, a menu the server returns) and follows it when it changes. `LabelMember`, `KeyMember`, `IconMember`, `BadgeMember`, `IsEnabledMember` and `ChildrenMember` map the fields, `TrailingTemplate` draws extra content at the end of a row with your object as `DataContext`, and your object is kept in `SidebarItem.Tag`. `SidebarItem` subclasses in `ItemsSource` are used as they are.

### Fixed

- **Markup extensions**: the generated token and text extensions (`ArcDesignTokenResource` and the localized text extensions) return `object` from `ProvideValue`, so they resolve in every property type.
- **Gallery**: the ArcWindow demos clip their title bar preview inside the rounded border instead of on the border itself.

## 0.4.0-preview.2 - 2026-11-06

A Dock layout in the new package `TKCode.Arc.Dock`, `ArcWindow` with an Arc title bar, vertical `ResizablePanels`, lighter controls and fixes for popups inside popups and for the base theme (issues #35, #38, #39 and #40).

### Added

- **Dock layout** (new package `TKCode.Arc.Dock`, `UseArcDock()`; issue #35): an IDE-style layout of panes (`DockPane`) in tab groups, nested in horizontal and vertical splits whose dividers are `ResizablePanels`, around a central document area. Write the tree in XAML (`DockSplit`, `DockGroup`, `DockDocumentArea`) or build a `DockWorkspace` in code; the model tidies itself (emptied groups go, one-child splits collapse, same-direction splits merge). Panes move with `Move(pane, DockTarget)` or the tab menu (Close, Close others, Close all, Move to › New group left/right/above/below, Dock to › Left/Right/Top/Bottom), keep their content instance when they move, and close from the tab, the menu or the keyboard (`PaneClosing` can cancel). Tabs scroll and list themselves in an overflow menu when they do not fit; document tabs show a close button and a modified dot. Keyboard: arrows, Home and End between tabs, Ctrl/⌘+Shift+arrows to reorder, Delete and Ctrl+F4/⌘+W to close, Shift+F10 for the menu. `SaveLayout` and `LoadLayout` write and read the layout as JSON (`tkcode-arc-dock`, version 1, hand-written reader and writer, no reflection). Built-in text in en-US, zh-CN and zh-TW. New gallery group "Dock".
- **Dock layout: drag and drop, floating**: drag a tab along its strip to reorder it (the other tabs spring aside) or away from it to dock it: a ghost follows the pointer, a compass over the group under the pointer joins or splits it, a ring over the document area docks beside all documents, edge buttons dock along the whole layout, a line in a tab strip shows where the tab goes, and the preview glides between targets. Drag a strip's empty part to move the whole group; Escape cancels. `ShowDockIndicators="False"` docks by the pointer's place in a group without the compass. Panes float with `Float`, the tab menu (Float) or by dropping them outside the layout, and dock back with `Dock` (to where they were), the menu, a double click on the title bar or by dragging their window onto the compass. `FloatingMode`: `Auto` (owned windows in classic desktop apps, floating cards inside the layout elsewhere, such as the browser), `Window`, `Overlay`, `Disabled`. Floating windows follow `Workspace.Floats` both ways and come back with a saved layout, pulled onto a visible screen; closing one closes its panes that can close and docks the others. On Wayland, windows open where the system puts them and dock back from the menu. New `FloatActiveCommand`.
- **Dock layout: auto hide, item sources, pane switcher, maximize**: `AutoHide` (tab menu, Shift+Escape) moves a tool to a strip on the layout edge nearest its group; its strip button slides it out over the content as a card (as wide as it was docked, at most 70% of the layout, inner edge resizable), and a click outside, Escape or focus leaving slides it back; `Pin` (the card's pin, the menu, `Dock`) returns it to its group. Auto-hidden panes are saved with the layout and can be declared in XAML through `DockWorkspace.LeftHidden` / `RightHidden` / `TopHidden` / `BottomHidden`. `DocumentsSource` / `ToolsSource` with `DocumentTemplate` / `ToolTemplate` make one pane per item (`DataContext` = item, optional `IDockItem` for id and title, `DockPane.IdOf`): adding an item opens its pane, removing it closes it, closing a tab removes the item from a writable list, and saved layouts restore these panes by id. Ctrl+Tab opens a pane switcher in most-recently-used order (release Ctrl to switch). A double click on a tab strip's empty part (or Maximize in the menu) makes a group fill the layout until restored. New `AutoHideActiveCommand`, `ShowPaneSwitcherCommand`, `ToggleMaximizeCommand`.
- **ArcWindow** (Extras): a desktop window with an Arc title bar, like WPF's `WindowChrome` (issue #38). The client area extends into the decorations and a `TitleBar` is drawn at the top in the theme's colors, with `LeftContent`, `CenterContent` (centered on the whole bar while it fits) and `RightContent` for your own controls. Dragging the bar moves the window, a double click maximizes or restores it, and the edges resize it. On Windows the bar is the system caption (system menu, Aero Snap) and its maximize button opens Windows 11 Snap Layouts; on macOS the traffic lights stay. `CaptionButtons` (`Auto`, `Drawn`, `System`, `None`) picks who draws minimize, maximize and close, and the bar's `Height` sets the title bar height the window asks the system for. Caption button tooltips are localized (en-US, zh-CN, zh-TW).

### Changed

- **ResizablePanels**: `Orientation` (`Horizontal`, the default, or `Vertical`), `Gap` (the space between panes, 1 by default) and panes added or removed at run time, which keep the sizes of the panes that stay (the others give up room in proportion). New `Vertical` example. The Dock layout uses it for its splits.
- **Controls**: rarely used template parts are built when first needed: the keyboard focus ring (Button, Checkbox, Switch, TabItem, Select and others), the Tabs scroll buttons and the Slider value bubbles. Button states map to pseudo-classes. A list of 500 buttons allocates 52.7 MB instead of 61.7 MB and keeps 35.5 MB instead of 41.7 MB. Text fields, selects, sliders and toggles get small motion and token updates.
- **Gallery (desktop)**: the gallery window is an `ArcWindow`; its own title bar class is gone.

### Fixed

- **Popups**: a `Select`, tooltip or other popup opened inside an `ArcPopup` dialog (a native popup window) no longer throws "Unable to create IPopupImpl and no overlay layer is found"; it opens as a native popup window (issue #40).
- **Base theme**: an application `ControlTheme` for one built-in type (for example `PopupRoot`) no longer turns off the whole base theme; only the types the app styles itself are skipped (issue #39).
- **Gallery (WebAssembly)**: switching pages no longer freezes the site; the WebAssembly host is published without ahead-of-time compilation by default (`-p:ArcAot=true` turns it on).

## 0.4.0-preview.1 - 2026-11-03

PropertyGrid for editing the properties of objects, multiline Table cells, Select and ColorPicker sizes, loading packages into a running app and a fix for DataGrid exports in the browser (issues #30, #34, #36 and #37).

### Added

- **PropertyGrid** (Extras): edits the properties of one or more objects in rows of label and editor, like the properties palette of a CAD or modeling tool (issue #30). Mark a class `[PropertyGridModel]` and the Foundation generator registers its properties with typed delegates at compile time (no reflection; AOT and trimming safe), reading `[Category]`, `[DisplayName]`, `[Description]`, `[ReadOnly]`, `[Browsable]` and the new `[PropertyGridOptions]`. Other types are registered in code with `PropertyGridTypes.Register<T>`, and Avalonia objects are described by their registered properties. Built-in editors are Arc's small fields (`Input`, `NumberField`, `Switch`, `Select`, `ColorPicker`, `DatePicker`); `Editors` adds custom ones by key, property name or type. Rows group by category, filter by search, show the selected row's description, expand nested values (structs are written back to their owner) and lists (with add and remove buttons), follow `INotifyPropertyChanged`, and edit several objects at once (`SelectedObjects`, with mixed values). Rows are `PropertyGridItem` controls with pseudo-classes for styling. New generator diagnostics ARCF030–ARCF032.
- **Table**: multiline cells (issue #37). `DataTableColumn.TextWrapping` (default `NoWrap`, one line with an ellipsis) and `MaxLines` let a column show line breaks and wrap long text; each row is as tall as its tallest wrapped cell, with 52 px (64 px in the compact layout) as the minimum. `CellTemplate` columns with `TextWrapping="Wrap"` grow the row to the template. Tables without a wrapping column keep the uniform row height and cost nothing extra; with one, wrapped text is measured only when data, font or column width changes. New `Multiline cells` example.
- **Select** and **ColorPicker**: `Size` (`Small`, `Medium`, `Large` for Select; `Small` and `Medium` for ColorPicker), so they line up with small text fields. The default stays Medium.
- **Foundation**: `ArcRuntime.UsePackages(arc => ...)` enables packages in a running application, for example the package of an assembly that a browser app downloads when a page first needs it (issue #34). The new packages are set up as at startup: their token identities, control themes, language catalogs, presets and commit callbacks are registered, and the applied theme is published again with their tokens, theme scopes included. Packages that are already enabled are skipped, and a conflict or a missing translation throws before anything changes.

### Changed

- **Gallery (WebAssembly)**: the Special components (`TKCode.Arc.Special`) are downloaded when the first Special page opens instead of at startup: the home page downloads 1.2 MB less (brotli), 22.2 MB before (issue #34). The gallery also stops running the static constructor of every documented control at startup: the API tables look up their types and properties only when a page shows them.

### Fixed

- **DataGrid**: exporting to xlsx or CSV in the browser no longer ends with an empty file and "export failed" (issue #36). The browser's save-file stream accepts only asynchronous writes, so the export is built in memory and then written with `WriteAsync`.

## 0.3.2-preview.2 - 2026-10-30

Nested submenus for the menus, row templates for TreeView, bindable inline options and a fix for building on Windows (issues #28, #29, #31 and #32).

### Added

- **TreeView**: `ItemTemplate` lays out the label area of each row with your own content, such as a name with its type, a status dot or a tooltip, while the tree keeps drawing the row, its fills, indent, chevron and icon and stays virtualized (issue #28). `DisabledSelector` and `TreeViewItem.IsDisabled` show nodes that cannot be selected; keyboard focus still reaches them, so a disabled folder still opens. `RowHeight` sets the height of every row, for example for two-line content.
- **Menus**: nested submenus for `DropdownMenu`, `ContextMenu` and any `MenuSurface` (issue #29). Nest `MenuEntry` elements inside a row (`MenuEntry.Items`, or `MenuEntry.ItemsSource`), or set `ChildrenSelector` for `ItemsSource` data. A row with a submenu shows a chevron and opens the submenu beside the menu on a click, ArrowRight, Enter or Space, or after the pointer rests on it for 100 ms; the pointer can cross other rows on its way into it. ArrowLeft or Escape close one level, Tab closes them all, and choosing a row at any level closes the whole menu and raises `ItemClicked` once. Submenus open on the left when there is no room on the right and keep that direction at deeper levels. New members: `MenuEntry.Items`, `MenuEntry.ItemsSource`, `MenuEntry.HasSubmenu`, the `:submenu-open` pseudo-class, and `ChildrenSelector` on `MenuSurface`, `DropdownMenu` and `ContextMenu`.
- **Core**: `SubmenuSafeZone` (`TKCode.Arc.Primitives`), the pointer path toward an open submenu, shared by the menus and `ModelMenu`.

### Changed

- **Breaking: inline option types are bindable.** `SegmentedOption`, `RadioOption`, `RadioCardOption`, `BillingToggleOption`, `FilterField`, `FilterOption`, `ReactionOption`, `SliderMark`, `GaugeThreshold`, `ActionSwapState`, `Announcement`, `ChatParticipant` and `HoverCardStat` now derive from `AvaloniaObject`, and their properties are styled properties. Options written inline in XAML take `{Binding ...}` and `{DynamicResource ...}` (for example a localized label), and the control that shows them follows later changes (issue #32). Constructors, object initializers and property names are unchanged, but code compiled against the old types must be rebuilt, and these objects must be created and changed on the UI thread. `FilterChip` stays an immutable value type.
- `BillingToggle.DefaultOptions` returns new options on each read, so toggles no longer share them.
- **Menus**: `MenuSurface.ItemClicked` is raised on the outermost surface for rows of every submenu level, so `DropdownMenu.ItemClicked` and `ContextMenu.ItemClicked` report nested rows too.

### Fixed

- **Build on Windows**: projects under `src/` count as libraries again on Windows, so `dotnet pack` produces packages and the XML documentation (the gallery's API tables) is written; generated sources left on disk (`GeneratedFiles/`) are never compiled a second time, and each target framework writes its own `GeneratedFiles/<tfm>` folder (issue #31). CI also builds on Windows.
- **Corners preset**: the analytics segment switches, KPI drilldown, metrics dashboard, small multiples, team members, source citations and gravity well take their radii from the radius tokens, so `t.Corners(...)` squares or scales them like the rest.
- **Usage forecast**: with motion off the chart no longer keeps a frame loop running after a change.

## 0.3.2-preview.1 - 2026-10-28

Arc no longer depends on AtomUI. Every package now depends only on Avalonia and on the new MIT package
`TKCode.Arc.Foundation`, so the whole dependency chain is under permissive licenses and closed-source applications can
publish Arc as a single file or with NativeAOT (issue #25). The application entry point and the theme API change; the
controls, their properties and the XAML (`{arc:ArcDesignTokenResource ...}`, `{arc:XxxTokenResource ...}`) do not. See
*Migrating from 0.3.1 to 0.3.2* below.

### Added

- **Foundation** (new package `TKCode.Arc.Foundation`): the theme manager (`ArcThemeManager`, `ArcTheme`,
  `ArcThemeState`, `ArcThemeBuilder`), theme presets (`ArcThemePreset`), local themes (`ArcThemeScope`), package
  registration (`AppBuilder.UseArc(...)`, `ArcBuilder`), languages (`ArcLanguage`, `ArcLanguageManager`) and a source
  generator for tokens, theme files and language catalogs. No reflection; trimming and NativeAOT safe. A control's
  theme loads the first time a control of that type is used.
- **ArcImage** and `ImageSource` (Core): background image loading (http, `avares://`, files, `data:`, bitmaps) with a
  shared cache, on desktop and in the browser.
- **ArcOverlayHost** (Core): a panel with its own overlay layer, so dialogs, drawers and sheets opened inside it stay
  within it.
- **Base theme** (Core): Arc's own themes for the Avalonia controls its templates use (`ScrollViewer`, `ScrollBar`,
  `ItemsControl`, `PathIcon`, `TextSelectionHandle` and the popup hosts). It steps aside when the application uses
  `FluentTheme` or `SimpleTheme`.
- **Scroll bars** look like `ScrollArea`: thin, shown while the pointer is over the view or while it scrolls, hidden
  at rest. `ScrollViewer.AllowAutoHide="False"` keeps them visible.
- **Corners theme**: `UseArcCorners()` and `t.Corners(style)`; ready-made `ArcCornerPresets.Square` and
  `ArcCornerPresets.Half`.
- **Menus**: long menus scroll inside `MaxDropDownHeight`.
- **Gallery**: the desktop window draws its own title bar (logo, title, pin on top; window buttons on Windows and
  Linux).

### Changed

- **Breaking: entry point.** `AppBuilder.UseAtomUI(b => b.UseDesktopControls().UseArc())` is now
  `AppBuilder.UseArc(arc => arc.UseArcControls())`. The `Application` class no longer needs to be `partial`.
- **Breaking: theme API.** `ThemeConfigBuilder`, `ThemeAlgorithm`, `IThemeManager.ApplyThemeAsync` and `WithArc(...)`
  are replaced by `ArcTheme.Apply(t => ...)`, `ArcThemeManager.Apply` / `ApplyAsync` and `WithTheme(...)` in `UseArc`.
- **Breaking: Pixel and Corners** are theme presets: `t.Pixel()` and `t.Corners(style)`. `ArcPixelTheme`,
  `ArcPixelScope`, `WithArcCorners` and `ArcCornerScope` are removed; a preset skips the packages the application has
  not registered.
- **Breaking: languages** move to `TKCode.Arc.Localization` (`ArcLanguage`, `ArcLanguageManager`); `UseLanguages` is
  on `ArcBuilder`.
- **Breaking: images and popups.** `AsyncImage` is replaced by `ArcImage` (`IsLoaded` is now `IsImageLoaded`).
  `ArcPopup` derives from Avalonia's `Popup`; `OpenMotion` and `CloseMotion` are `ArcPopupMotion`,
  `AdjustPlacementAnchor` lost its `ref flipX, ref flipY` parameters, and `IsOpen` stays true until the exit motion
  finishes. `ArcPopupFrame` replaces `BaseMotionActor`, and `ArcOverlayHost` replaces `ScopeAwareOverlayLayerPanel`.
- **Breaking: mobile token identities** are `MobileButton`, `MobileCheckbox`, `MobileDialog`, `MobileSwitch` and
  `MobileToast`, so they no longer share names with the desktop controls.
- Arc no longer shares its theme with AtomUI controls; applications that mix the two stay on 0.3.1-preview.6.
- **Performance**: `Button` builds its loading spinner the first time it loads; `Select` values and field messages shape their text only when needed.

### Fixed

- **ToastStack**: a toast dismissed while the stack resumes its timers no longer breaks the resume.
- **DataGrid**: the search box of the filter list is drawn again (it had no template).
- **PasswordField**: long strength labels no longer overlap the strength bar (#23).
- **Gallery**: the text box of the env variables event log is drawn again (it had no template).
- **Popups**: menus, selects and popovers draw their whole shadow again; the popup host clipped it, so their corners looked square.
- **Gallery**: the swipe actions inbox demo has its header, a live count and avatars, like Arc's.

### Migrating from 0.3.1 to 0.3.2

1. Remove every `AtomUI.*` package reference and `using AtomUI...;` line; Arc brings in what it needs.
2. Replace `UseAtomUI(...)` with `UseArc(...)` and rename `UseArc()` (the controls) to `UseArcControls()`. The other
   package calls keep their names and move into the `UseArc` callback.
3. Replace theme requests with `ArcTheme.Apply`. A change names only what changes; the rest of the state stays.
4. The `App` class may drop its `partial` keyword; nothing generates code into it any more.
5. With the .NET 11 SDK and `PublishAot`, set `<UseOptimizedPublish>false</UseOptimizedPublish>` in the application
   project.

```csharp
// 0.3.1
AppBuilder.Configure<App>()
          .UsePlatformDetect()
          .UseAtomUI(builder =>
          {
              builder.UseDesktopControls();
              builder.UseArc();
              builder.UseArcBlocks();
              builder.UseLanguages(LanguageTags.EnUS, [LanguageTags.EnUS, LanguageTags.ZhCN]);
          });

// 0.3.2
AppBuilder.Configure<App>()
          .UsePlatformDetect()
          .UseArc(arc => arc
              .UseArcControls()
              .UseArcBlocks()
              .UseLanguages(LanguageTags.EnUS, [LanguageTags.EnUS, LanguageTags.ZhCN])
              .WithTheme(t => t.Appearance(ArcAppearance.System)));
```

```csharp
// 0.3.1
var builder = new ThemeConfigBuilder()
    .WithAlgorithms(ThemeAlgorithm.Default, ThemeAlgorithm.Dark)
    .WithArc(arc => arc.Accent(ArcAccentPreset.Blue).MotionMode(ArcMotionLevel.Reduced));
await manager.ApplyThemeAsync(new ThemeRequest(IThemeManager.DEFAULT_THEME_ID, builder.Build(),
                                               ThemeTransitionReason.UserRequest));

// 0.3.2
ArcTheme.Apply(t => t
    .Appearance(ArcAppearance.Dark)
    .Accent(ArcAccentPreset.Blue)
    .MotionLevel(ArcMotionLevel.Reduced));
```

| 0.3.1 (AtomUI) | 0.3.2 |
|---|---|
| `AppBuilder.UseAtomUI(b => ...)`, `UseDesktopControls()` | `AppBuilder.UseArc(arc => ...)` |
| `UseArc()` (the controls) | `UseArcControls()` |
| `UseArcCore`, `UseArcBlocks`, `UseArcAdvancedCharts`, `UseArcSpecial`, `UseArcWorkflow`, `UseArcMobile`, `UseArcPixelTheme`, `UseArcGallery` on `IAtomUIBuilder` | The same names on `ArcBuilder`; new `UseArcCorners()` |
| `builder.UseLanguages(...)` | `arc.UseLanguages(...)`, same arguments |
| `partial class App`, `ApplicationStartup.Attach` | Not needed |
| `ThemeConfigBuilder`, `WithAlgorithms(ThemeAlgorithm.Dark)` | `t.Appearance(ArcAppearance.Dark)` (or `Light`, `System`) |
| `IThemeManager.ApplyThemeAsync(new ThemeRequest(...))` | `ArcTheme.Apply(t => ...)`, `ArcThemeManager.Current.Apply` / `ApplyAsync` (await it; never block on it on the UI thread) |
| `WithArc(a => a.Accent(preset or color))` | `t.Accent(preset or color)` |
| `WithArc(a => a.Token(name, value))` | `t.Token(name, value)` |
| `WithArc(a => a.ControlToken(catalog, control, name, value))` | `t.Token(identity, name, value)` |
| `WithArc(a => a.MotionMode(level))` | `t.MotionLevel(level)` |
| `WithArcCorners(style, scope)`, `arc.Corners(style, scope)`, `ArcCornerScope` | `t.Corners(style)`, `ArcCornerPresets` |
| `ArcPixelTheme.CreateRequest(...)`, `WithArcPixel(...)`, `ArcPixelScope` | `t.Pixel()`, `ArcPixelPresets`; back to Arc with `t.RemovePreset(ArcPixelPresets.Slot)` |
| `using AtomUI.Localization;` | `using TKCode.Arc.Localization;` |
| `Application.Current.GetLanguageManager()`, `ILanguageManager` | `ArcLanguageManager.Current` |
| `GetLocalizer().Get(kind)`, `Format(kind, args)` | `XxxLangResources.Get(kind)`, `XxxLangResources.Format(kind, args)` |
| `LanguageChanged`, `ChangeLanguage(tag)` | `Changed`, `Set(tag)` (or `ArcLanguage.Changed`, `ArcLanguage.Set`) |
| `FormattingCulture`, `CurrentLanguage` | `ArcLanguage.Culture`, `ArcLanguage.Current` |
| Mobile token overrides by catalog | Identities `MobileButton`, `MobileCheckbox`, `MobileDialog`, `MobileSwitch`, `MobileToast` |
| `AtomUI.Controls.ImageSource`, `AsyncImage`, `IsLoaded` | `TKCode.Arc.ImageSource`, `ArcImage`, `IsImageLoaded` |
| `ArcPopup` on AtomUI's `Popup`, `BaseMotionActor` | `ArcPopup` on Avalonia's `Popup`, `ArcPopupFrame`; `OpenMotion` / `CloseMotion` are `ArcPopupMotion` |
| `AdjustPlacementAnchor(placement, ref flipX, ref flipY)` | `AdjustPlacementAnchor(placement)` |
| `ScopeAwareOverlayLayerPanel` | `ArcOverlayHost` |
| AtomUI's themes for `ScrollViewer`, `ScrollBar`, `ItemsControl` and the popup hosts | Arc's base theme; scroll bars hide at rest (`ScrollViewer.AllowAutoHide="False"` keeps them) |

- **Windows and overlays.** Without AtomUI's window theme, a plain Avalonia `Window` has no overlay layer unless its
  template has a `VisualLayerManager` with `EnableOverlayLayer="True"`. `ThemeSwitcher` needs one for its transition;
  without it, it switches directly.
- **AtomUI controls.** An application that also uses AtomUI controls no longer gets one shared theme for both. Stay on
  0.3.1-preview.6 until those screens are moved to Arc.

## 0.3.1-preview.6 - 2026-10-28

### Added

- **Cascader** (Extras): pick one node of a hierarchy level by level, such as province, city and district (#22). The
  field, menu surface, gliding highlight and clear button match `Select`; a parent opens its children in a column to
  the right and the menu width springs to its new size. Data is read through delegates (`ChildrenSelector`,
  `TextSelector`, `ValueSelector`, `DisabledSelector`, `IsLeafSelector`), so nothing is reflected. `SelectedItem`,
  `SelectedValue` and `SelectedPath` stay in step, and a value written before the data arrives is kept and resolved
  when it does. Options: `LeafOnly`, `ExpandTrigger` (click or hover), `ShowFullPath`, `PathSeparator`, `IsClearable`,
  `IsReadOnly`, `ColumnWidth`. Full keyboard support, with a Gallery page and six demos.

## 0.3.1-preview.5 - 2026-10-28

### Added

- **Audio** (new packages `TKCode.Arc.Audio`, `TKCode.Arc.Audio.Native` and `TKCode.Arc.Audio.Browser`): the
  `IAudioPlayer` abstraction behind the media blocks with a silent simulated backend by default, desktop playback
  through a miniaudio shim (`ArcAudioNative.Use()`, native libraries under `runtimes/<rid>/native`) and WebAssembly
  playback through an HTML audio element (`ArcAudioBrowser.UseAsync()`).
- **Blocks**: `MediaPlayer` (cover art, playlist, seek bar, previous and next, volume with mute; compact and flat
  variants) and `FileUpload` (drop zone, file list, per-file progress and status, validation, single-file mode).
- **Special**: a new Cursor group with `DotGrid`, `GravityWell` and `InkFluid` pointer effects.
- **Gallery**: the Northstar dashboard demo at `/demo`, a copy of uiarc.dev/demo with its eleven pages (Overview,
  Analytics, Customers, Projects, Team, Activity, Status, Integrations, Developers, Billing, Settings) and the sign-in
  page, built from Arc components and blocks; open it from the home page's "Live demo" button or the top menu's
  "Demo". `tools/docshots` gains `route <address> <out.png>` to render any gallery address.

### Fixed

- **ArcContentSwap**: showing a control again after it was swapped out no longer throws "already has a visual
  parent" (switching the Webhooks inspector between Payload and Headers crashed the app).
- **Charts**: the value-axis tick next to the average line stays hidden, so "Avg 44" no longer overlaps "40".
- **Webhooks**: Payload and Headers each open at their first line instead of the other tab's scroll position.

## 0.3.1-preview.4 - 2026-10-27

### Added

- **Terminal** (new package `TKCode.Arc.Terminal`, net10.0 and net11.0): the `TerminalView` control and a managed facade
  over libghostty-vt (VT parsing, screen state, selection, input encoding), moved here from the TKCode app. The native
  library ships under `runtimes/<rid>/native`; the binaries are not committed, `tools/terminal/sync-native.sh` copies
  them in from the TKCode build before packing. The namespaces stay `TKCode.Terminal.Core` and `TKCode.Terminal.Avalonia`.

## 0.3.1-preview.3 - 2026-10-27

### Added

- **Blocks**: about 25 new blocks in Analytics (`MetricExplorer`, `MetricsDashboard`, `KpiDrilldown`, `CohortRetention`,
  `MrrWaterfall`, `RevenueExplorer`, `UsageForecast`, `UptimeStatus`, `HorizonChart`, `ConnectedScatter`,
  `JourneyFlow`, `ChoroplethExplorer`), Developer (`ApiKeys`, `Webhooks`, `Integrations`, `EnvVariables`), People
  (`TeamMembers`, `TeamDirectory`, `RolesPermissions`, `InvitePeople`, `ProfilePage`), Finance (`BudgetVariance`,
  `MarketTerminal`) and LineCharts (`LineReplay`, `SmallMultiples`), each with Gallery pages, demos and tests.
- **RichTextEditor** and **ActionSwap** controls, with Gallery pages and demos.
- **Mobile**: `Dialog`, `Toast`, `ActionSheet`, `Toolbar`, `PullToRefresh`, `Radio` and `IconButton`, keyboard
  avoidance, and Arc motion for the Mobile controls.
- **Gallery**: the Desktop app checks for updates and sets the macOS Dock icon; the Browser host can load map data over HTTP.

### Changed

- **Table**, **Editors**, **Selects** and **Toggles** are reworked; the Table sources moved within `Tables/`.

### Fixed

- **TimePicker**, **FilterMenu**: the empty area of a row ignores pointer input (#20); **Combobox**: clearing no longer opens the list.
- **Password**: the show/hide choice stays consistent with the input state (#21).
- **Gallery**: a duplicated IME commit in the sidebar search box on Windows.

## 0.3.1-preview.2 - 2026-10-26

### Added

- **Corners theme** (new package `TKCode.Arc.Themes.Corners`, `WithArcCorners(style, scope)`): a global corner style
  made of token overrides only, square or scaled corners for every Arc control, with colors, borders, shadows and
  motion unchanged. The Gallery's Appearance panel and the Theming guide cover it.
- **Mobile**: `ListGroup` / `ListItem`, `Sheet`, `TextField` and `Searchbar`; `Navbar` gets a large-title mode and
  `Button` more variants. Gallery pages and demos for `MobileListGroup`, `MobileNavigationStack` (including tabs with
  stacks) and `MobileSheet`.
- **Core tokens**: further design tokens and `ArcTokens` helpers so themes can bind corner radii.

### Changed

- **Pixel theme**: the radii and theme resources are regenerated from the shared corner table.
- **Blocks**: `WeekCalendar` draws its head and grid edges with the new edge tokens.

### Fixed

- **Stepper**: the glow of the current step is no longer clipped (#19).

## 0.3.1-preview.1 - 2026-10-26

### Added

- **Mobile** (new package `TKCode.Arc.Mobile`, call `UseArcMobile()`): the first touch-first controls, `Button`
  (press state, 44 x 44 touch target, no hover), `Switch`, `Page` (header, content and footer inside the device's safe
  area), `Navbar` and `Tabbar` / `TabbarItem`. The package depends on `TKCode.Arc.Core` only and has its own namespace
  `TKCode.Arc.Mobile`, so its `Button` and `Switch` can sit next to the desktop ones. It has not been verified on
  Android or iOS devices yet, and it still pulls `Avalonia.Desktop` and `AtomUI.Desktop.Controls` in through
  `TKCode.Arc.Core`.
- **Gallery › Mobile**: a Mobile section with a phone-frame preview: iPhone 15, Pixel, small phone and tablet,
  portrait and landscape, a status bar, a simulated safe area and a soft-keyboard placeholder. It is a desktop
  simulation, not a device.
- **Pixel theme** (new package `TKCode.Arc.Themes.Pixel`, call `UseArcPixelTheme()`): square corners, hard shadows, a
  hand-tuned limited palette in light and dark (`ArcPixelTheme.CreateRequest(dark)`, `ArcPixelScope` picks which
  packages it covers), plus the Silkscreen and VT323 pixel fonts (SIL OFL) in `TKCode.Arc.Fonts`
  (`WithArcPixelFonts()`). The Gallery's Appearance panel has a Style switch, Arc or Pixel.
- **Tables › TreeTable**: a table with nested rows, tri-state selection, hierarchy-preserving sort, lazy-loaded
  children and treegrid keyboard navigation. The Gallery marks new components with a New badge for 60 days.
- **Core tokens**: `EdgeThickness`, `FocusEdgeThickness`, 30 `RadiusStep*` and 8 `EdgeThickness*` design tokens, so a
  theme can change corner radii and border widths; every default equals the value it replaces. `ArcTokens.BindCornerRadius`
  and `ArcPixelRendering` (aliased edges, nearest-neighbour bitmaps).

### Changed

- **Gallery** (web): the WebAssembly host is published without ahead-of-time compilation again, because the compiled
  build crashed at startup; `-p:ArcAot=true` turns it back on. Its icon URLs are versioned so browsers drop the old
  favicon.

### Fixed

- **Carousel**: a slide whose timer had already run out no longer advances the rotation again without yielding; it
  starts a fresh interval.

## 0.3.0-preview.5 - 2026-10-24

### Added

- **Blocks › Auth** (`TKCode.Arc.Blocks`): `SignIn`, `SignupForm`, `LoginSplit`, `LoginCentered`, `LoginImmersive`,
  `OtpInput`, `OnboardingIllustration` and `MultiStepForm`: sign-in and sign-up flows with providers, one-time codes,
  validation and success states, an illustrated onboarding and a multi-step form. Docs and demos in English, 简体中文
  and 繁體中文.
- **Workflow canvas** (new package `TKCode.Arc.Workflow`, call `UseArcWorkflow()`; the look and the run animation follow
  the workflow graph of Arc's free Hero section block): `WorkflowCanvas` shows a `WorkflowGraph` of steps and
  connections on a dotted canvas and plays its runs. Set each step's state as your run goes: when a step finishes, the
  data draws along its edges in the accent before the next step shows as running, a skipped branch turns dashed and
  fades, and every step reports its result and time. Steps without a position are arranged in ranks, top to bottom or
  left to right; the whole workflow shows at actual size and shrinks like a screenshot when it does not fit.
  `WorkflowNodeCard` (one row, or two rows when compact) also works on its own. Pan with a drag or the wheel, zoom with
  Ctrl / ⌘ + wheel, a pinch or the + / − keys, or with the `WorkflowZoomControls` bar; edges can be curves, right angles
  or straight lines; a workflow the canvas arranged glides into place when it changes, and switches to Arc's phone
  layout under 520 wide. Arrow keys move between steps (Alt follows the connections), Enter opens a step
  (`NodeActivated`), and screen readers hear failures and the end of a run. Built-in text in English, 简体中文 and
  繁體中文; docs and demos in all three. With `IsEditable` people drag steps (they snap to the grid), select
  several with Shift + drag, move the selection with the keyboard and delete it; `IsLocked` steps stay put, and
  `GraphEdited` reports each finished edit. People connect steps by dragging from an output to another step (a
  step can have named ports, such as a condition's "Yes" and "No"), move or remove an edge by its end, select and
  delete edges, and connect from the keyboard with C. Each connection is checked (no loops, matching `DataType`s,
  `MaxConnections`); `ConnectionRequested` adds your own rules, and `ConnectionDroppedOnCanvas` tells you where a
  connection was let go on the empty canvas. `WorkflowGraph.History` undoes and redoes the edits made on the canvas
  (Ctrl / ⌘ + Z), and `History.BeginGroup()` makes your own changes one undoable edit. Copy, cut, paste and duplicate
  steps with the usual keys (the clipboard carries them as JSON between apps). `NodeTemplates` gives the cards of a
  `Kind` of step their own content (`WorkflowNodeTemplate`), with inputs and switches that keep their own keys.
  `WorkflowMinimap` shows the whole workflow with the part on screen; a workflow of 500 steps stays responsive, and
  only the cards near the view are built once a workflow has more than 300 steps. Toolbar buttons bind to the canvas's
  commands (`UndoCommand`, `DeleteSelectionCommand`, `ZoomInCommand`, …), which enable and disable themselves.
- **Core**: `PanZoomTransform` and `WheelRouter` (pan-and-zoom view math and wheel, trackpad and pinch routing) and
  `LayeredGraphLayout` (a deterministic layered layout for directed graphs, about 2 ms for 500 nodes).

### Changed

- **Gallery** (web): the published site is compiled ahead of time to WebAssembly as well as trimmed. On a CPU four times
  slower than an M5, opening an Accordion row on its docs page cost the main thread 6.7 ms a frame and dropped about six
  frames; compiled, it costs 3.0 ms and drops none. The first visit downloads more (26 MB instead of 13.5 MB, brotli) and
  the image takes about 12 minutes longer to build; `-p:RunAOTCompilation=false` publishes without it.

### Fixed

- **SiteFooter**: a footer was never released once it had been shown. With the default content it listened to the
  static sample columns, so every footer stayed in memory with its whole page. A footer now listens to its columns and
  links only while it is in a visual tree, and catches up with what changed while it was away.
- **SemanticZoom**: a map kept listening to its `Organization` after it left the window, so an organization that
  outlives the map (a view model's, or shared sample data) kept every map that had shown it, with its caches (about
  30 MB per visit of the gallery page). The map and its panel now listen only while attached and rebuild on return if
  the organization changed meanwhile.
- **AgentStatus**: the pill kept listening to a host's `Simulation` and `Steps` after it left the window; it now
  listens only while attached, and clearing `Steps` releases the old steps too. The gallery demos dispose their
  simulations when the page goes.
- **Menus**: a sheet (`MenuSurfaceVariant.Sheet`, such as `UserMenu` in a narrow window) closed by its popup (a click
  outside, the window losing focus, the anchor leaving) left its scrim over the window, swallowing every click; the
  scrim now fades out. A closed sheet also stops listening to the window's size, which kept the menu and its anchor's
  page in memory.
- **ChatThread**: the reaction picker no longer writes debug lines (with a stack trace on every close) to the console.
- **Gallery**: a page whose last focused element had lost the focus stayed in memory after the visitor moved on; the
  shell now takes the focus before it replaces a page. Visiting every page three times now keeps no old page in memory
  (before, the managed heap grew by about 44 MB per round).
- **Controls kept alive by the data they show**: these controls listened, for their whole life, to collections, items,
  commands or helpers the app hands them, which usually outlive the view. A view model or a shared list therefore kept
  every control that had shown it, with its page, and the dead controls kept reacting to every change. They now listen
  only while they are in a visual tree and catch up with what changed while they were away:
  - `TKCode.Arc`: `TreeView`, `ChatThread` (messages and `TypingParticipantIds`), `Markdown` (`Stream`), `FilterToolbar`
    (`ActiveFilters`), the charts (`Series` values and `ItemsSource`), `Gauge` (`Thresholds`), `Slider` and
    `ElasticSlider` (`Marks`), `Reactions` (`Options`), `BottomSheet` (`Detents`), `TokenTextEditor` (a shared
    `TokenRenderer`), `ButtonGroup` and its menu button (`Menu`), and `SwipeActions` (a row that left kept handlers on
    the shared actions).
  - `TKCode.Arc.AdvancedCharts`: `DataGrid` (its rows and their items once it has left the window, and column renderers
    shared from resources; `Columns.Clear()` now lets the columns go).
  - `TKCode.Arc.Blocks`: `AiChat`, `AiAnswer`, the reply text and answer document sources, `ArenaPromptForm`,
    `PromptTestCases`, the AI panel tables, `KanbanBoard` (lane heads and the views of deleted cards were kept by their
    avatars), `ProjectBoard`, `AvailabilityPicker`, `ReleaseReadiness`, `WeekCalendar`, `LayoutMorph`, `RevenueGlobe`,
    `CustomerGalaxy`, `SecuritySettings`, `UsageBilling`, `SettingsCommand`, `SiteHeader`, `SiteFaceStack`,
    `CtaSetupCard` and `PageHeader` actions (`Command`).
  - `TKCode.Arc.Special`: the five explainers, `AgentPlan` (and a suspended `AgentPlanSimulation`) and `ContextWindow`.
    `AgentTimelineLiveDriver` keeps running until it is stopped, as before; its docs now say to stop or dispose it when
    the timeline goes away.
- **AiChat**: a reply asked for while the chat is out of a window (`Send`, `Retry` or an edit from code) no longer
  streams unseen; it waits, thinking, and starts when the chat is shown, as leaving the window already stopped replies.
- **SemanticZoom**: the baked avatar bitmaps are disposed when the cache is cleared (a theme change, an overflow) and
  when the map leaves, instead of waiting for the finalizer.
- **AI answers**: a code block taken out while it was highlighting now releases its highlighting session.
- **DataGrid**: the block requests of a `DataSource` dispose their cancellation sources.
- **Accordion** and **ExpandableCard**: their dividers are filled strips instead of one-sided borders. Avalonia draws a
  border with an uneven thickness as a path (two outlines and a boolean exclude) and builds it again on every size
  change, which happened every frame while a row or a card opened. The look is unchanged, pixel for pixel.
- **Markdown** and the AI answers now use StreamMark `0.1.0` (was `0.1.0-alpha.25`). A Markdown view that had left
  the window stayed subscribed to its document, so a document or stream that outlives the view (a chat message
  the app keeps) kept the view and its page in memory. Code blocks and tables also stop rebuilding their pens and
  outlines on every frame while content above them opens.

## 0.3.0-preview.4 - 2026-10-24

### Added

- **Special components › AI** (`TKCode.Arc.Special`, original designs that take Arc's Pro behaviour and motion as a
  reference): `AgentStatus` (live status pill that opens into the recent steps, with a built-in `AgentRunSimulation`),
  `ToolCall` and `ToolCallGroup` (tool call rows with input and output, inline approval and retry, a transcript
  simulation), `AgentPlan` (editable, reorderable draft plan that becomes a live checklist), `AgentTimeline` (replay of a
  multi-agent run on one time axis, with handoffs, span cards, pinning, scrubbing and a live mode) and `ContextWindow`
  (200-cell token budget grid with a compaction threshold, legend and send / attach / compact actions). Docs and demos in
  English, 简体中文 and 繁體中文.
- **Blocks › Headers and footers** (ported from Arc's free blocks): `SiteHeader` (sticky header that turns solid on
  scroll, gliding current-link marker, mega menu panels whose height springs and whose content slides in from the side
  you moved toward, mobile menu sheet), `SiteFooter` (link columns with a validating newsletter, a minimal row, and a
  large fading arch mark), `CtaSection` (centered, split beside a setup card that completes itself, dismissible
  banner) and `NewsletterSignup` (email signup framed by a stack of past issues; subscribing drops the next issue onto
  the front).
- **Blocks**: the model arena, the eighth block of the AI group (original design): a blind test of two models. One prompt goes
  to two anonymous models, both answers stream in on one shared clock in whole words whatever the real speeds, and the
  vote reveals the models. Each answer shows time to first token, speed and cost measured on the raw stream, a failed
  answer keeps its text and offers a retry of that model alone, and the standings rank the models by win rate and replay the
  change the first time they are opened after a vote. `ModelArena` takes `Contestants`, `Prompts` and an `IArenaRunner`; in a
  narrow container the answers become tabs.
- **Blocks**: document extraction, the ninth and last block of the AI group (original design): turns a document into typed data
  and shows where each value came from. A quiet viewer draws the document on white paper beside an editable form; while a
  model reads, the fields fill in one by one, the text each value came from is tinted, and pointing at a field or its text lights
  both and draws a curved link. Values below a confidence threshold carry the model's reason and a "Looks right" button, a
  value that does not fit its type is null and blocks "Accept all", and the JSON and Schema tabs show the typed result and the
  schema sent to the model. `DocumentExtraction` takes `Samples` (document plus schema) and an `IDocumentExtractor`.
- **AnnouncementBar**: `DismissalDuration` lets a remembered dismissal expire (the gallery's sponsor banner comes back
  after a day); `null`, the default, keeps the bar hidden for good, as before.

### Changed

- **Gallery**: the language has its own menu in the top bar instead of a row in the Appearance popover. The first start
  picks English, 简体中文 or 繁體中文 from the system's language (the browser's preferred languages on the web), and a
  language chosen in the menu is remembered for the next start (local storage on the web, a small file in the local
  application data folder on the desktop).
- **Gallery**: a Friends section and page on the home page, a sponsor banner, a placeholder while a docs page loads, and a
  page that opens at the top and stays there until you scroll.

### Fixed

- **Combobox** (#9): a focused field drew a dark 3px ring around a dark border. Arc's focused combobox only turns its border
  to `BorderStrong`; its halo is transparent, so the ring is gone.
- **Gallery** (#8, #10): the examples stage no longer clips a view to its bounds, which cut off the left side of the inline edit
  frame and of the focus rings that sit a few pixels outside a control.
- **Gallery** (#11): a NativeAOT publish of the desktop gallery (`-p:PublishAot=true`) showed "This page could not be loaded"
  on every docs page, and no screenshots. The page text and the screenshots are resource-only assemblies that Avalonia
  finds by name, and NativeAOT keeps no metadata for an assembly whose types nothing uses; the desktop host now roots
  both (`TrimmerRootAssembly`).

## 0.3.0-preview.3 - 2026-10-23

### Fixed

- **Select**: the option highlight was square. Its corner radius was only copied to the glide indicator when the
  property changed, and the theme sets the default (14), which never raises a change; it is now applied when the list is
  created.
- **Select**: with the Full motion level the menu faded out after a pick, over the text below the field, although the
  documented behavior is to close at once. `ArcPopup` has a new `IsExitInstant` (Select sets it): at Full the popup
  closes without an exit motion; Reduced still fades out.
- **Combobox, MorphSelect**: clicking the input on macOS could end the app with an `NSInvalidArgumentException`.
  Opening the list wrote an empty text into the accessibility live region, and Avalonia.Native raises a notification with
  a nil value for it. The announcer now only receives messages.

## 0.3.0-preview.2 - 2026-10-23

### Added

- **Special components (Illustrations)**: five animated AI explainers in the new package `TKCode.Arc.Special`
  (`UseArcSpecial()`), each a reusable, data-driven card with three-language docs, examples and tests: `AgentLoop` (a
  head with a gradient trail circles gather context, take action and verify; context blocks stack up, tool calls drop
  out of the ring and resolve, checks pass or send the loop round again), `MixtureOfExperts` (a router scores every
  expert for each token, packets travel to the top-k experts within their capacity, a load balance bar and an active
  parameter readout; hover, focus or pin a token or an expert to inspect it), `SpeculativeDecoding` (a seeded draft
  model guesses ahead, the target checks the guesses in one pass, accepted tokens fly into the answer; a draft length
  slider and a race against the target alone), `PromptCache` (requests share a cached prefix: cache write, hits, a
  partial hit after an edit, a time to live that drains and expires, cost and first-token savings) and `ReasoningTree`
  (beam search over thoughts with seeded scores, pruning and the winning path, in a four-column tree or an outline on
  narrow cards). They share the public base `Explainer` (a story clock with play, pause, step, restart, speed,
  autoplay when seen, looping and reduced-motion behavior) and the data type `ExplainerModel`. Every number is computed
  from the data (costs, scores, acceptance, routing, capacity); sample data and model names are invented.
- **Blocks (Projects)**: five project blocks in `TKCode.Arc.Blocks`, each a reusable, data-driven control with
  three-language docs, examples and tests: `WeekCalendar` (week, work week, day, three-day and agenda views with a mini
  month, color-coded calendars and time zones; drag on the grid to create, move and resize events in 15-minute steps,
  edit them in popovers and undo the last change), `AvailabilityPicker` (a group meeting time picker: day cards with a
  gliding highlight, per-person free and busy marks, a booking step), `ProjectBoard` (a compact sprint board whose
  cards fly to the next stage, with an All work / My work filter and a sprint line), `ReleaseReadiness` (a checklist
  that unlocks an asynchronous release action, with progress, owners, success and failure states) and `KanbanBoard`
  (physical drag and drop with lift, tilt and a drop spring, keyboard and touch dragging, swimlanes by person, live
  work-in-progress limits, quick add and a details drawer). People are `ProjectPerson`s with generated avatars; shared
  parts (FLIP for custom panels, a thin progress line, a live-region announcer) are internal.
- **Blocks (Showpieces)**: six self-drawn showpiece blocks in `TKCode.Arc.Blocks`, each a reusable, data-driven control
  with three-language docs, examples and tests: `ActivityTerrain` (a week of hourly activity as an orbit-and-zoom 3D
  terrain that presses flat into a heat map), `RevenueGlobe` (a live payments map on a dotted globe, with a day timeline
  to replay or scrub; its land comes from a 0.5° Natural Earth mask), `CustomerGalaxy` (2,400 accounts as a turning galaxy that regroups into
  clusters, with totals beside it), `SemanticZoom` (an organization map you zoom from teams to projects to one task, with
  breadcrumbs, a minimap and a guided tour), `LayoutMorph` (one set of cards in six views, from a grid to a 3D ring and a helix,
  each card flying to its new place on its own spring) and `ExplodedView` (a screen that comes apart into labelled
  layers as you scroll). Shared parts are internal: projection and plane homographies, orbit and 2D cameras, inertia,
  a self-drawn stage, zoom controls, a hover card, rolling numbers and a text cache.
- **Core**: `RollingDigitsFalloff.None`, for rolling digits that are only clipped and never fade.
- **Core**: `ArcSurface.Elevation`, an inherited attached property (`Base` / `Raised`). Dialogs, drawers, bottom
  sheets, popovers and menus set it to `Raised`, so their content knows it sits on `SurfaceRaised`.
- **Button**: the `:raised` pseudo-class on a raised surface. A ghost button there fills with
  `GhostRaisedHoverBackground` on hover and press (the foreground mixed into `SurfaceRaised`, 7% dark and 5% light):
  `SurfaceMuted` is only a few steps off `SurfaceRaised` (`#242424` against `#1F1F1F` in dark), so the hover nearly
  vanished in dialogs.

- **Gallery**: the docs site serves files for AI assistants, generated from the docs pages when the image is built
  (`gallery/TKCode.Arc.Gallery.Llms`): `https://docs.tkcode.si/llms.txt`, an index of every guide, component and block;
  `llms-full.txt` with every page in one file; every page as Markdown at its address plus `.md` (such as
  `/components/button.md`), with the Simplified and Traditional Chinese pages under `/zh-CN/` and `/zh-TW/`; and an
  agent skill under `/skills/tkcode-arc/` (`SKILL.md`, a component catalog and a review checklist). The AI and MCP
  guide shows how to use them.

- **Core**: motion building blocks for the AI blocks: the springs `ArcSpring.Quick` (0.25) and `Settle` (0.33); the
  `ArcContentSwap` modes `Label`, `Crossfade` and `Lift` with `EnterDuration`, `ExitDuration`, `EnterDelay`,
  `EnterOffset` and `MeasuresExiting`; `GlidingIndicator.FadeDuration` and a tween `MoveTo`; `SpringSizeDecorator.IsHeld`
  and `CapsToAvailable`; and the new `ArcRing`, a circular progress ring that can trail its value. Text helpers:
  `WordDiff` (a word-level diff that keeps `{{ name }}` markers whole), `WordPacer` (streaming text released in whole
  words on a 34 ms clock) and `TextRangeDecoration` with `DecoratedTextBlock` (per-line rounded backgrounds, strikethrough
  and underline on character ranges, repainted without relayout). 23 more Lucide glyphs in `ArcIcons`.
- **Blocks**: the Model picker, the first block of the AI group (original design, not published to NuGet with the
  other Blocks yet): a pill that shows the chosen model and its effort, a menu with featured models, an effort setting
  and the other models by provider (flyouts, or pages in a narrow window), and a summary with a confirmation after
  each change. `ModelPicker` is built from `ModelPill`, `ModelMenu` and `ModelSummary`; models are `AiModel` and
  `AiModelProvider` objects.
- **Blocks**: Agent memory, the second block of the AI group (original design): a card that shows what an assistant
  remembers, with a capacity meter, two switches, filters by group, a search that highlights hits, in-place editing,
  forgetting with a few seconds to undo, a pill that files a just-noted memory, and a field that adds one by hand and
  sorts it into a group. Memories are `MemoryItem` objects in `AgentMemory.Memories` (or a list you give as
  `MemoriesSource`); `CommitAsync` saves a change first and rolls it back in place when it fails, `ClassifyAsync` sorts
  new memories, and every word comes from `AgentMemoryLabels`.
- **Blocks**: the AI composer, the third block of the AI group (original design): the prompt box of an AI app with a text
  area that grows from one to eight lines, "/" commands and "@" mentions that become tokens, attachments picked from the
  plus menu, pasted or dropped that upload in place (long pastes become attachments), tool toggles, a model pill with an
  effort row, a character counter with a limit, and a send button that turns into a stop button with a progress ring.
  `AiComposer` reports a send as an `AiComposerMessage` (text, tokens, ready attachments, model, effort, tools); the host
  starts the reply and sets `IsGenerating`. `ModelPill` gains a toolbar appearance and `ModelMenu` an inline effort row.
- **Special inputs**: `TokenTextEditor`, a multi-line editor whose tokens (commands, mentions, variables) act as single
  units, with configurable triggers that report a query for your own list. `MentionInput` is now built on it with no
  change in behavior.
- **Blocks**: the AI chat, the fourth block of the AI group (original design): a chat with an assistant that fills its
  container, with a conversation menu, a model button and a new chat button on top, a thread of turns and a single-row
  message box. Replies stream in as Markdown in whole words, with collapsible reasoning, tool chips that open to their
  searches or queries, numbered citations that preview their source, and actions to copy, retry, rate and switch between
  versions; editing a message or retrying a reply makes a new version of the turn. `AiChat` asks an `IAiChatResponder`
  (a stream of events) or waits for your code to fill the `AiChatReply`; the thread follows new text at the bottom with a
  jump button when scrolled away. `AiComposer` gains an inline layout (`Layout = Inline`), `ModelPill` a header
  appearance and `ModelMenu` a simple layout.
- **Overlays and Content**: `HoverCard` opens on keyboard focus after `OpenDelay` with `OpensOnFocus`, closes on Escape
  without moving focus, has `CardPadding` and is exposed as a tooltip; `Markdown` gets `RevealFadeDuration`,
  `RevealFadeInReducedMotion` and `IsPaced` for hosts that pace the streamed text themselves.
- **Blocks**: the AI answer, the fifth block of the AI group (original design): a page that answers one question like an
  article, with a reasoning row, source cards, an answer streamed in whole words with headings, lists, a table, code and
  numbered citations, and three-way lighting between a citation, the sentence it supports and its source card. Under the
  answer are actions (copy with sources, answer again with a model submenu, thumbs with a reasons list, share link, a
  version pager), the model line, related questions and a follow-up box. `AiAnswer` asks an `IAiAnswerResponder` or shows a
  finished answer; asking again replaces the answer in place and keeps the versions of the question.
- **Blocks**: the AI side panel and the prompt studio, the sixth and seventh blocks of the AI group (original design).
  `AiSidePanel` is an assistant beside a page the person reads: it reads the whole page, answers about it or about a
  selection, and proposes changes as a word diff (`AiDiffText`, `AiDiffTable`) that the person applies, discards or undoes
  from an Undo pill; it becomes a bottom sheet on narrow widths. `PromptStudio` edits a prompt template with coloured
  variable chips, runs it on saved test cases through a `PromptRunHandler`, and compares, promotes and undoes versions,
  with version and model menus, variable fields, a Run button and an output panel. `TokenTextEditor` gains `TokenParser`
  and `TokenRenderer` for custom inline tokens.

### Changed

- **Gallery**: the Illustrations group (Data flow, Payment flow, Multi-region failover, Vector search and the five new
  explainers) is listed in the sidebar's Special components section after Blocks, as on uiarc.dev; its pages keep their
  `/components/<slug>` addresses (`GalleryCatalog.Special`).
- **Sidebar**: `ResizeMode` now defaults to `Overlay`: the layout width changes at once (the page is laid out once) and
  only the pane springs. Bind the page's `RenderTransform` to `PageShift` to let it glide along, or set
  `ResizeMode="Push"` for the previous behavior (the width springs and the page is laid out on every frame).
- **Performance**: the motion scheduler advances each driver once per frame and raises `Changed` once; retargeting a
  `MotionValue` to the same target with the same spec no longer restarts it; a `LiveLoop` listens for layout and viewport
  changes only while it is wanted and its owner is visible (a hidden spinner in every Button no longer costs anything on
  each layout pass); the modal backdrop blur, `ArcContentSwap` and other animated blurs use cached `ArcBlur` effects;
  `SpringSizeDecorator` lays out only when the size changes by a device pixel; the DataGrid search box waits for a pause
  in typing, searches cell by cell without building a text per row, and rows appended to the source are added without
  reloading the grid.
- **Performance, ActivityTerrain**: the bars are drawn as anti-aliased quads (each face a rectangle through a projective
  matrix, pushed out 0.3px so neighboring faces still meet without a seam) instead of a new path and a 0.6px seam stroke per
  face, and faces too thin to see (sides in the heat map, bars of zero height) are skipped. A frame while the terrain turns,
  switches metric or changes view costs about a fifth of the GPU time it did, and the UI thread allocates no geometry per
  face (410 KB a frame to 34 KB while orbiting).
- **Breaking, repository move**: the repository now lives at `AIDotNet/TKCode.Arc` (it was `AtomUICommunity/TKCode.Arc`),
  and the XAML namespace follows it. Change `xmlns:arc="https://github.com/AtomUICommunity/TKCode.Arc"` to
  `xmlns:arc="https://github.com/AIDotNet/TKCode.Arc"`, and the Lucide icons namespace from
  `https://github.com/AtomUICommunity/TKCode.Arc/lucide` to `https://github.com/AIDotNet/TKCode.Arc/lucide`. The old
  addresses no longer resolve to any type.
- **Gallery**: the WebAssembly site downloads about 1.5 MB less before its first frame (12.0 MB to 10.5 MB, brotli). The
  docs pages and guides in all three languages were most of the gallery assembly; they now live in the resource-only
  `TKCode.Arc.Gallery.Content`, which the site leaves out and serves as files, fetching a page when it is shown. The
  desktop gallery reads them as resources and calls `WithGalleryContent()`.
- **Performance (Showpieces, Core)**: self-drawn labels, captions and rolling numbers no longer lay their text out again
  on every frame (Avalonia's `FormattedText` re-shapes its text each time it is drawn). `ActivityTerrain`, `LayoutMorph`,
  `SemanticZoom` and the Showpieces' panel numbers draw cached text layouts in the caller's color, one layout for every
  color and fade, and Core's `RollingDigits` keeps its glyphs as layouts too (a new `Foreground` no longer lays them out
  again). Same pixels; less garbage per frame (a LayoutMorph view change: 86 KB to 17 KB on the UI thread).

### Fixed

- **Tabs, PageHeader, Breadcrumb**: a data template given to these controls (`ContentTemplate`, `ItemTemplate`) is no longer built
  with `null`. The panel and body hosts attached the template before the content and kept it while clearing the content, and
  a breadcrumb item's width reserve did the same, so a template that read its data (`item.Title`) threw a
  `NullReferenceException` the first time a tab, a body or a breadcrumb was shown.
- **Core**: `ArcContentSwap` no longer builds its `ContentTemplate` for null content. Setting `Content` to `null` (or
  setting the template while there was no content) built a user's template with `null`, so a template that reads its
  data threw; the template is now only attached while there is content.
- **DataGrid**: a column's `EditTemplate` is no longer built with a `null` context when the edit ends. Clicking away from
  a custom editor (the Health slider in the custom-cells example) cleared the editor's content while the template was
  still attached, and the template threw a `NullReferenceException` that closed the app.
- **Core**: an `ArcContentSwap` that left the window in the middle of a change came back half transparent. A stopped
  `MotionValue` stayed in the scheduler and was snapped back to the value it had stopped at once its owner was detached;
  it now only snaps while it is still animating.
- **Core**: anchored popups (menus, selects, tooltips, hover cards, popovers) drew their floating shadow with square
  corners again since 0.3.0-preview.1, so a faint square corner showed past the surface's rounded ones. The shadow
  follows the surface's corner radius again, scaled with `ArcZoom.Scale`.
- **Sidebar**: after the sidebar was collapsed to the rail and opened again, its header, filter box and rows kept the
  width of the first frame of the opening spring: content was pushed past the pane's right edge (by most of the rail's
  width with `ResizeMode="Overlay"`, by a pixel with `Push`).
- **Motion**: `ArcBrushTransition` mixes solid colors with premultiplied alpha. It was Avalonia's `BrushTransition`, a
  plain ARGB mix, and `Transparent` is transparent white, so fading a fill in from or out to `Transparent` (ghost
  buttons, menu rows) passed through a translucent light gray that flashed on dark surfaces. Other brushes still switch
  halfway. The class now derives from `InterpolatingTransitionBase<IBrush?>` instead of `BrushTransition`.
- **TagInput, Textarea, TimePicker**: a focused field drew a heavy dark 3px ring around its border. Arc's halo is
  `--focus-ring: transparent` (light and dark), so only the border turns `Foreground`. `FieldFrame` no longer draws the
  halo, and `HasFocusRing` and the `FieldFrameToken` `FocusRing*` values are removed.
- **LayoutMorph**: pictures are drawn from copies made at the size they are shown on screen (rounded up in steps of 1.25,
  rebuilt only when that step changes, never larger than the picture; the open detail draws the picture itself). Fifteen
  640 × 800 pictures took 30.7 MB of GPU textures, more than Avalonia's 28 MB budget, so they were uploaded again on every
  frame: a resting grid now repaints in about a third of the time at 2x, and pictures shown small no longer alias. On a GPU
  compositor the carousel's cards are drawn from bitmaps while the ring turns or is dragged (about half the frame); they
  are vectors again half a second after it rests. A bitmap picture drawn into again keeps its old copy until `Image` changes.

## 0.3.0-preview.1 - 2026-10-22

### Added

- **Core**: `ArcZoom.Scale`, an inherited attached property for apps that scale their window content. Anchored popups
  (menus, selects, tooltips, hover cards, popovers) draw in the window's overlay layer, outside the scaled container, so
  they could not follow the zoom; they now lay out at the inherited scale. `ArcPopup.Surface` returns the surface that
  was assigned to `Child` (the popup now hosts it in a scaling element, so `Child` itself is that element).
- **ExpandableContent**: the ExpandableText clamp, toggle and motion around any content, such as selectable text, a
  read-only editor or rendered Markdown. The clamp ends on a line of the content's first visible text (`TextBlock`,
  `SelectableTextBlock`, or a control that implements the new `IExpandableLineSource`); other content clamps at
  `Lines × LineHeight`. `ExpandableText` and `ExpandableContent` share the new `ExpandableClamp` base class.
- **ExpandableText**, **ExpandableContent**: `IsFadeEnabled` turns off the fade over the last line.

### Changed

- AtomUI is pinned to 6.2.8; 0.2.0-preview.1 was built on 6.2.7.
- **ExpandableText**: while collapsed, the text is laid out only to the line after the clamp, and in full when it opens.
  A 600-line text measured about 1ms collapsed instead of about 135ms. Text with inline controls is still laid out in
  full, so a link below the clamp can take focus. The clamp now ends on the text's own line boundaries instead of
  `Lines × LineHeight`.
- **ExpandableText**: `Lines`, `IsExpanded`, `MoreLabel`, `LessLabel`, `LineHeight`, `IsOverflowing` and
  `ExpandedChanged` are now declared on the new `ExpandableClamp` base class. Code that uses them through
  `ExpandableText` is unchanged.

### Fixed

- **ExpandableText**: a change of `IsExpanded` that arrives with a new data context, for example in a recycled item
  template, no longer animates or scrolls the page.
- **Switch**, **Checkbox**: a value that arrives with a new data context, for example when a detail view is reused for
  the next item, shows at once; the thumb no longer slides and stretches, and the check mark no longer draws in, as if
  the user had clicked.
- **Progress**: a `Value` change that leaves the whole percentage unchanged no longer restarts the spring or updates the
  readout and the accessibility status. A download that reports hundreds of times a second now costs one update per
  percent.
- **SegmentedControl** and the other gliding-indicator toggles: a hidden control no longer places its indicator on
  every layout pass of the window; it is placed when the control is shown again.
- **GlidingIndicator**: the outline pen is kept between frames instead of being created on every render.
- TreeView and JsonViewer: a second change to the rows before the next layout pass, while rows from the first change were
  still closing, threw `IndexOutOfRangeException` in `RowTop`. The panel now refreshes its row geometry as soon as the
  rows change.

## 0.2.0-preview.1 - 2026-10-21

### Added

- **Targets**: the libraries also build for `net8.0`, next to `net10.0` and `net11.0`. The net8.0 build needs StreamMark
  `0.1.0-alpha.25`, which adds net8.0 to its packages.
- **Markdown** (`TKCode.Arc`): an outline and find. `GetOutline`, `ScrollToPoint`, `ScrollToAnchor`, `Find` and
  `GetSelectedText`, with the `IsDocumentReady`, `MatchCount`, `CurrentMatchIndex` and `HasSelection` properties and the
  `DocumentReady` and `SearchChanged` events. A host can build an outline sidebar, a find bar and a copy action around the
  document.
- **RichTextEditor** (`TKCode.Arc`): `TrySetMarkdown` imports Markdown and returns a `RichTextImportReport` that lists what
  the editor could not keep (`RichTextImportIssueKind`: heading depth, fence info strings, tilde fences, tables and so on).
- **DataGrid** (`TKCode.Arc.AdvancedCharts`, in the repository, not on NuGet yet): cell renderers (badge, progress, link,
  icon text, checkbox, actions), validation rules (required, range, max length, pattern), conditional format rules, a
  `CellInvoked` event, a context menu event, CSV export options, and filter and layout state.
- **Blocks** (`TKCode.Arc.Blocks`, in the repository, not on NuGet yet): the command palette dialog; search results with
  value and date filters, details and actions; sidebar collapse and resize modes; the reworked notification center.

### Changed

- AtomUI is pinned to 6.2.7; 0.1.1-preview.1 was built on 6.2.6. The AtomUI dependency moves with the Arc version.
- DataGrid CSV export neutralizes spreadsheet formulas by default (`NeutralizeCsvFormulas`), and a paste larger than
  `MaxPasteCells` (1,000,000 cells by default) is refused.
- On .NET 8 and 9 the DataGrid's natural text sort uses a built-in comparer; on .NET 10 and later it uses
  `CompareOptions.NumericOrdering`, as before.

### Fixed

- `LiveLoop.Start` returns early when it is already delivering frames, so a caller that starts the loop on every pointer
  move no longer re-reads the gates each time.

## 0.1.1-preview.1 - 2026-10-21

### Added

- **Components**: the Activity, Content, Editors, Illustrations, Media and SpecialInputs categories, plus
  ButtonGroup, SplitButton, Card, Reactions, SwipeActions and the Color, Date, DateRange and Time pickers.
- **Core**: the `MotionTimeline` and `LiveLoop` motion drivers, the `SharedElement` primitives, `ArcBlur` and
  `ArcViewport`.
- **Blocks** (`TKCode.Arc.Blocks`): the AppShell blocks (Sidebar, PageHeader, CommandPalette, SearchResults) and the
  Settings blocks (SettingsPage, SecuritySettings, BillingOverview, UsageBilling, CancelFlow, SettingsCommand).
- **AdvancedCharts** (`TKCode.Arc.AdvancedCharts`): a new project that starts with the DataGrid control.
- **Gallery**
  - A component's page is its docs page with live examples embedded by `<Demo name="..." />`; each demo is an
    `.axaml` file and its Code tab shows that source.
  - A Docs section in the sidebar, and Cmd/Ctrl+K to focus the search from anywhere in the window.
  - API tables generated from the XML docs, with zh-CN and zh-TW translations; shell text and docs pages in
    en-US, zh-CN and zh-TW.
  - Markdown rendering and code highlighting through StreamMark `0.1.0-alpha.23`, the first release that runs in
    the browser.
  - A WebAssembly host (`TKCode.Arc.Gallery.Browser`) and app icons for the Desktop and Browser hosts.
- **Distribution**
  - The Gallery WebAssembly image is built on GitHub and pushed to
    `ghcr.io/atomuicommunity/tkcode-arc-gallery`; it is served with brotli, pre-compressed files and browser caching.
  - Release builds of the Gallery desktop app: Windows and Linux (unsigned), macOS (signed and notarized).
  - NuGet packing and publishing from `ci.yml` with nuget.org Trusted Publishing.
- **Tools**: scripts for the API docs translation pipeline and `tools/branding/build_icons.py`.
- A Simplified Chinese README and a Sponsors section.

### Changed

- The per-category `_Shared` helpers are replaced by the shared Core primitives.
- Gallery pages moved from per-category `Pages/*.cs` registrations to `Docs/` pages and `Demos/` examples.
- `design/` is no longer tracked in git.
- XML `<summary>` text added to public properties and events on many controls; it feeds the Gallery API tables.

### Fixed

- Motion: a loop waiting out a pause could leave the renderer idle with its frame request pending; frames now keep
  coming.
- HoldToConfirm, ConfirmMorph (hold mode), the Tabs panel and the Carousel viewport changed a reused clip without
  invalidating the clipped visual, so the hold fill did not move and a growing panel or resized carousel kept a stale
  clip.
- Countdown: a wheel at rest is drawn as a plain glyph, which halves the frame time of a ticking face.
- Slider and ElasticSlider threw from `Math.Clamp` when XAML set `Minimum` above the current `Maximum`
  (for example `Minimum="360" Maximum="900"`).
- Tabs no longer scrolls the page around it when the selected tab changes; the tab list reveals the selected tab
  itself.
- Gallery Browser: native Skia is built for WebAssembly and trimming is skipped on publish.

## 0.1.0-preview.1 - 2026-10-20

First preview release.

[1.3.3-preview.7]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.3-preview.6...v1.3.3-preview.7
[1.3.3-preview.6]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.3-preview.5...v1.3.3-preview.6
[1.3.3-preview.5]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.3-preview.4...v1.3.3-preview.5
[1.3.3-preview.4]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.3-preview.3...v1.3.3-preview.4
[1.3.3-preview.3]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.3-preview.2...v1.3.3-preview.3
[1.3.3-preview.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.3-preview.1...v1.3.3-preview.2
[1.3.3-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2...v1.3.3-preview.1
[1.3.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2-preview.8...v1.3.2
[1.3.2-preview.8]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2-preview.7...v1.3.2-preview.8
[1.3.2-preview.7]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2-preview.6...v1.3.2-preview.7
[1.3.2-preview.6]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2-preview.5...v1.3.2-preview.6
[1.3.2-preview.5]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2-preview.4...v1.3.2-preview.5
[1.3.2-preview.4]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2-preview.3...v1.3.2-preview.4
[1.3.2-preview.3]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2-preview.2...v1.3.2-preview.3
[1.3.2-preview.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.2-preview.1...v1.3.2-preview.2
[1.3.2-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.1...v1.3.2-preview.1
[1.3.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.0...v1.3.1
[1.3.1-preview.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.1-preview.1...v1.3.1-preview.2
[1.3.1-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.0...v1.3.1-preview.1
[1.3.0]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.2.0...v1.3.0
[1.3.0-preview.4]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.3.0-preview.3...v1.3.0-preview.4
[1.3.0-preview.3]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.2.0...v1.3.0-preview.3
[1.2.0]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.1...v1.2.0
[1.2.0-preview.6]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.2.0-preview.5...v1.2.0-preview.6
[1.2.0-preview.5]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.2.0-preview.4...v1.2.0-preview.5
[1.2.0-preview.4]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.2.0-preview.3...v1.2.0-preview.4
[1.2.0-preview.3]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.2.0-preview.1...v1.2.0-preview.3
[1.1.1-preview.5]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.1-preview.4...v1.1.1-preview.5
[1.1.1-preview.4]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.1-preview.3...v1.1.1-preview.4
[1.1.1-preview.3]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.1-preview.2...v1.1.1-preview.3
[1.1.1-preview.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.1-preview.1...v1.1.1-preview.2
[1.1.1-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.0...v1.1.1-preview.1
[1.1.0]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.0.0...v1.1.0
[1.1.0-preview.7]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.0-preview.6...v1.1.0-preview.7
[1.1.0-preview.6]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.0-preview.4...v1.1.0-preview.6
[1.1.0-preview.5]: https://github.com/AIDotNet/TKCode.Arc/compare/v1.1.0-preview.4...v1.1.0-preview.6
[1.0.0]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.4.0-preview.6...v1.0.0
[0.4.0-preview.6]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.4.0-preview.5...v0.4.0-preview.6
[0.4.0-preview.5]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.4.0-preview.4...v0.4.0-preview.5
[0.4.0-preview.4]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.4.0-preview.3...v0.4.0-preview.4
[0.4.0-preview.3]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.4.0-preview.2...v0.4.0-preview.3
[0.4.0-preview.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.4.0-preview.1...v0.4.0-preview.2
[0.4.0-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.2-preview.2...v0.4.0-preview.1
[0.3.2-preview.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.2-preview.1...v0.3.2-preview.2
[0.3.2-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.1-preview.6...v0.3.2-preview.1
[0.3.1-preview.6]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.1-preview.5...v0.3.1-preview.6
[0.3.1-preview.5]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.1-preview.4...v0.3.1-preview.5
[0.3.1-preview.4]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.1-preview.3...v0.3.1-preview.4
[0.3.1-preview.3]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.1-preview.2...v0.3.1-preview.3
[0.3.1-preview.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.1-preview.1...v0.3.1-preview.2
[0.3.1-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.0-preview.5...v0.3.1-preview.1
[0.3.0-preview.5]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.0-preview.4...v0.3.0-preview.5
[0.3.0-preview.4]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.0-preview.3...v0.3.0-preview.4
[0.3.0-preview.3]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.0-preview.2...v0.3.0-preview.3
[0.3.0-preview.2]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.3.0-preview.1...v0.3.0-preview.2
[0.3.0-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.2.0-preview.1...v0.3.0-preview.1
[0.2.0-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.1.1-preview.1...v0.2.0-preview.1
[0.1.1-preview.1]: https://github.com/AIDotNet/TKCode.Arc/compare/v0.1.0-preview.1...v0.1.1-preview.1
[0.1.0-preview.1]: https://github.com/AIDotNet/TKCode.Arc/releases/tag/v0.1.0-preview.1
