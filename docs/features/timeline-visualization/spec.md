# Feature: Daily Activity Timeline - Group Lanes

**Status:** Initial implementation. Follow-up review is still needed for
daylight-saving behavior and data-source-specific category support.

## Problem Statement

The current Insights summary aggregates activities and does not show when
different activities occurred together. For example, a user can work in an
application while attending a meeting. A single sequence of mutually exclusive
time blocks cannot faithfully represent that day.

The selected **Group lanes** prototype provides the visual direction: rows
share a horizontal time axis, with individual activities shown as intervals.
The current prototype is illustrative only and does not read tracked history.

## User Stories

- As a user, I want to select a day and see recorded activities on a shared
  timeline so I can understand what I did and when.
- As a user, I want meetings and other activities to remain visible when they
  overlap so I can see what happened during a meeting.
- As a user, I want related activities presented in labeled groups so I can
  compare activity types without losing individual events.
- As a user, I want to inspect a particular activity so I can see its name,
  source, start, end, and duration.
- As a user, I want to switch between grouping approaches, including an
  ungrouped view, without changing the timeline visualization.
- As a user, I want to filter by text, event type, category, and group so I can
  focus on relevant activity, including individual GitLab commit moments.

## Proposed Scope and Definitions

The following are proposed defaults for review, not decisions already accepted
by the user.

- Replace the three-view prototype in **Insights > Activity Timeline** with
  the Group lanes experience backed by real local history.
- Show one selected local calendar day, defaulting to today. Use a horizontal
  axis covering that day, with scrolling where needed. Do not restrict the data
  to the prototype's 08:00-17:00 sample window.
- Include recorded system activities, Teams meetings, completed user tasks,
  non-revoked completed breaks, and available Jira and GitLab activity records.
  Represent GitLab commits, Jira records, and available current-session raw
  system events as points, not artificial-duration activities. Low-level raw
  events are not persisted for historical days.
- An **occurrence** is a source record represented as an interval or a point,
  retaining its source identity and available descriptive metadata. A **group**
  is an explicit, named association of occurrences provided by a grouping
  approach. A **lane** is a visual row for a group or for raw occurrences.
  Groups can overlap, and an occurrence may belong to more than one group.
  Co-occurrence alone does not establish a parent, project, or meeting
  relationship.
- Provide initial grouping options **By source**, **By name**, and
  **Ungrouped / raw records**. The first is a proposed default. Name grouping
  uses the exact available occurrence description, as in the existing summary
  strategy; it does not infer a project. Ungrouped shows the available
  individual source records without semantic grouping; a layout may still use
  rows and sub-rows to prevent overlap.
- Provide text, event-type, category, and group filters. Categories and
  memberships come from the selected source or grouping approach when
  available; do not infer them from labels or silently categorize unmatched
  records. Current local sources do not yet provide categories, so their
  records appear under **Uncategorized** until a category-producing source or
  grouping provider is supplied.
- Render overlaps without assigning an exclusive winner. Concurrent
  occurrences in different lanes share the same horizontal position;
  concurrent occurrences in the same lane use separate visible sub-rows.
- The initial release is a read-only historical view. Ongoing events are
  excluded until completed; the interface must state this limitation. A
  refresh reloads completed history without modifying tracked data.
- Do not show a combined duration total in the initial release. Individual
  durations describe recorded intervals, not proof of exclusive attention.

## Proposed Visualization Abstraction

The visualization consumes a common, source-independent timeline result. The
following responsibilities are separate contracts, not a prescribed class
hierarchy or an implementation already present:

1. **Occurrence source:** accepts a selected local-day range and supplies
   available original records, including intervals intersecting that range and
   points occurring within it. Source adapters map records without modifying
   stored data. A later source can replace or augment an adapter without
   changing the renderer.
2. **Normalized occurrence:** carries a stable source-qualified identity,
   event type, description and searchable metadata; either an interval with
   original start/end or a point with its occurrence time; and available
   category identifiers. Preserve provenance so details can be traced to the
   source record. Categories may be absent.
3. **Grouping provider:** takes normalized occurrences and returns named,
   stable group identifiers, labels, optional group intervals and metadata,
   and occurrence-to-group memberships. Distinct groups may share a label;
   group intervals may overlap. Membership can be zero, one, or many; each
   membership references an input occurrence. Keep unassigned occurrences
   accessible as **Ungrouped** rather than dropping them. Grouping does not
   alter event timestamps or create factual relationships based solely on
   overlap.
4. **Filter and projection:** apply the selected criteria to occurrences and
   their group memberships, then project the matches into lanes and sub-rows.
   Filtering must not overwrite or permanently modify source data or grouping.
5. **Renderer:** draws intervals, point markers, groups, and details from the
   projected result; it must not know which repository, grouping algorithm,
   category system, or LLM produced it.

The initial source/name/ungrouped approaches exercise the contracts. Future
key-based, category-based, and LLM-produced groupings must be usable by adding
or replacing a provider, not rewriting the renderer or filter semantics. An
LLM integration, category editor, and general rule-management UI are **not**
part of this proposal's initial implementation. Future LLM grouping must be
explicitly opted into before any external data transfer and must preserve
provenance and unassigned records.

Source and provider capabilities, unavailable fields, and failures must be
reported explicitly. Never silently substitute a different source or grouping.
The raw view means records actually available from the chosen sources; it must
not claim to reconstruct low-level events that were never retained. Verify
whether historical instantaneous system events and commit subtype metadata are
available before promising complete coverage; communicate any limitations.

## Functional Requirements

### FR1: Select and load a day

Provide a date picker, a refresh action, a loading indication, and a visible
selected date. Load occurrences whose intervals intersect that local day,
including those that started on a previous date, and points occurring within
that day. Changing the date or refreshing must not leave results from an older
request displayed as the new date's data. If there is no data, show a clear
empty state rather than a sample day.

### FR2: Place intervals on a common axis

All lanes use the same local-time axis. Position each interval by its actual
start and end; retain gaps rather than filling them. Display the portion
intersecting the selected day while retaining the original times in details.
Use half-open intervals `[start, end)` for intersection and overlap, so events
touching at a boundary are adjacent, not concurrent. Handle local day
boundaries and daylight-saving transitions using actual stored timestamps;
do not assume that every local day is exactly 24 elapsed hours.

### FR3: Preserve overlaps and occurrence identity

Do not truncate, merge, or suppress an occurrence merely because another one
overlaps it. Render each distinct occurrence so it can be selected, including
identical or fully nested intervals within one lane. Sub-rows may increase the
lane height. Repeated data retrieval must not display duplicate copies of the
same source occurrence; distinct events with the same label or timestamps
must remain distinct.

### FR4: Inspect an occurrence

Selecting an occurrence displays its description, source, event type, available
groups and categories, and original time information. For intervals, show
start and end including dates where relevant and recorded duration; for points,
show their occurrence time without suggesting a duration. When an interval
crosses the selected day's boundary, distinguish its displayed portion from
its full interval. Selection must be possible by mouse and keyboard, including
for short segments whose labels do not fit. Do not rely on color alone.

### FR5: Breaks, missing data, and failures

Display non-revoked completed breaks in their own lane, without hiding
overlapping meetings or activities. Do not infer that a meeting or activity
ended because a break occurred. Exclude revoked breaks.

Represent a valid zero-duration occurrence as a selectable point marker if a
source provides one. Do not turn invalid reversed intervals into valid bars:
report an actionable warning with a count of omitted records while displaying
other valid data. If a data source fails to load, show an error identifying the
affected source and allow retry; do not present partial results as a complete
day.

### FR6: Accessible and usable presentation

Label the axis, lanes, and controls; expose each occurrence's details to
assistive technology. Support keyboard navigation and a visible focus
indicator. At narrow window widths preserve the common time scale and provide
horizontal scrolling rather than compressing intervals into an unreadable
chart. Maintain sufficient contrast and readable text independently of color.

### FR7: Grouping selection

Allow the user to select among available grouping providers and the ungrouped
view. Switching grouping must preserve each occurrence's source identity and
time, and preserve active filters where their identifiers remain applicable.
Show the selected grouping and make missing or unavailable providers explicit.
Groups with no visible matching occurrences need not occupy a lane. Where a
provider supplies an explicit group interval, show it without obscuring its
members or overlapping groups. A bounding interval must not be presented as
continuous recorded activity when its members have gaps.

### FR8: Text, event-type, category, and group filters

Provide a case-insensitive substring text filter over available occurrence
descriptions, searchable source metadata, and group labels. For a group-label
match, include the group's eligible members; for an occurrence match, include
only that occurrence. Do not change timestamps or fabricate matching content.
Make clear that searching is limited to metadata available from the sources;
it does not inspect the contents of applications, meetings, or commits.

Provide multi-select filters for event type (including meetings, breaks, and
GitLab commits), available categories, and groups from the selected grouping.
Use stable identifiers rather than display-label equality. Proposed filter
semantics: alternatives within the same filter are OR; active text, event-type,
category, and group filters combine with AND. With no selection in a dimension,
that dimension is unrestricted. A selected group applies to its memberships;
an occurrence in several groups appears only in the selected matching lanes,
while keeping one source identity. Expose an **Uncategorized** option for
records without categories and **Ungrouped** for records without membership.

Filter options must reflect the selected day and grouping, including options
for currently selected values; if a grouping switch invalidates a selected
group, remove that selection and inform the user. Clearing filters restores
all available occurrences for the day. Distinguish no matching results from no
source data. If reliable commit subtype information is unavailable for a
record, expose it as an unknown GitLab event, not as a confirmed commit.

## Acceptance Criteria

### AC1: Meeting and work overlap

**Given** a meeting runs from 10:00 to 11:00 and an application activity runs
from 10:15 to 10:45 on the selected day  
**When** the timeline is displayed  
**Then** both occurrences appear in their respective lanes at their actual
times on the same axis  
**And** the activity is visibly aligned within the meeting interval  
**And** selecting either occurrence shows its own details.

### AC2: Overlap within one lane

**Given** two meetings in the same lane run from 10:00 to 11:00 and 10:30 to
11:30  
**When** the timeline is displayed  
**Then** both intervals are separately visible and selectable in sub-rows  
**And** neither interval is shortened or hidden by the other.

### AC3: Adjacent and duplicate-looking events

**Given** distinct occurrences in one lane run from 09:00 to 09:30 and from
09:30 to 10:00, and two other distinct occurrences have identical names and
times  
**When** the timeline is displayed  
**Then** the adjacent occurrences are not treated as overlapping  
**And** both identical-looking occurrences remain separately selectable.

### AC4: Crossing midnight

**Given** an occurrence runs from 23:30 on Monday to 00:30 on Tuesday  
**When** the user selects Tuesday  
**Then** the timeline shows its Tuesday portion from 00:00 to 00:30  
**And** its details show the original Monday-to-Tuesday interval and its
one-hour recorded duration.

### AC5: Break during a meeting

**Given** a non-revoked break overlaps a meeting  
**When** the user opens the selected day  
**Then** both are visible in their own lanes with their original intervals  
**And** a revoked break is not displayed.

### AC6: Date, empty state, and failures

**Given** a selected day has no completed occurrences  
**When** loading succeeds  
**Then** the user sees the selected date and a no-data message, not mock data.

**Given** a source cannot be loaded or contains invalid intervals  
**When** the timeline is displayed  
**Then** the user sees the relevant error or warning rather than a silently
incomplete result  
**And** a failed source can be retried.

### AC7: Refresh and ongoing events

**Given** an event is ongoing  
**When** the timeline is loaded  
**Then** it is not shown and the completed-history limitation is visible.

**Given** that event has completed and is available to the relevant source  
**When** the user refreshes the same day  
**Then** its recorded interval appears without changing the selected date.

### AC8: Keyboard and narrow windows

**Given** multiple overlapping and short occurrences  
**When** the user navigates with a keyboard  
**Then** each occurrence can receive visible focus and be selected for details.

**Given** a narrow application window  
**When** the chart is wider than the available space  
**Then** the user can scroll horizontally and the time positions remain
aligned across all lanes.

### AC9: Switching grouping and preserving identity

**Given** two Jira-related activities and a meeting overlap in time  
**When** the user switches from source grouping to name grouping and then to
ungrouped records  
**Then** every original occurrence remains individually selectable with the
same identity and timestamps  
**And** its position does not change except for its lane or sub-row.

### AC10: Replaceable source and grouping provider

**Given** a different source adapter supplies compatible interval and point
records  
**And** a grouping provider returns compatible groups and memberships  
**When** they are selected  
**Then** the same renderer and filter behavior display their records without
source-specific or grouping-specific rendering changes  
**And** unavailable sources or failed providers produce an explicit error
rather than a silent substitution.

**Given** a provider supplies two distinct, overlapping groups with the same
label and explicit time bounds, each with its own member occurrences  
**When** they are displayed  
**Then** both group identities, their intervals, and their members remain
distinguishable and selectable.

### AC11: Text and type filtering

**Given** a meeting named "Jira planning", an activity with "JIRA" in its
description, and an unrelated activity  
**When** the user searches for `jira`  
**Then** the meeting and Jira activity are shown and the unrelated activity is
not.

**Given** a Jira-labeled group contains two otherwise differently named
activities  
**When** that group label matches the text search  
**Then** both eligible members are shown in that group.

**Given** a meeting, a break, a GitLab commit, and a different GitLab event  
**When** the user selects only meetings, only breaks, or only GitLab commits  
**Then** respectively only meetings, only breaks, or only confirmed commits
are shown. A commit is selectable as a point at its recorded occurrence time.

### AC12: Category, group, and combined filters

**Given** group A contains occurrences X and Y, group B contains Y and Z, and
only Y has category Work  
**When** the user selects groups A and B and category Work  
**Then** only Y is shown, once in each selected group lane  
**And** both representations identify the same source occurrence.

**When** the user also enters text that matches neither Y nor either group  
**Then** no occurrence matches  
**And** clearing filters restores X, Y, and Z. Unassigned and uncategorized
records can be selected using their respective filter options.

### AC13: Boundaries and unsupported data

**Given** a point occurs exactly at the start of the selected day and another
at the start of the next day  
**When** the selected day is displayed  
**Then** the first point is shown and the second is not.

**Given** a historical source has no retained raw events or reliable commit
subtype information  
**When** the user requests those records or the commits-only filter  
**Then** the limitation is visible and unsupported records are not presented
as confirmed commits.

## Edge Cases and Risks

- Overnight events must be retrieved by intersection, not only by start date.
- Local daylight-saving transitions can repeat or skip clock labels; preserve
  actual chronological order and distinguish ambiguous times where needed.
- Several simultaneous events in one lane can make the lane tall; never hide
  events to preserve a fixed height.
- Very short events need accessible selection without visually implying a
  longer duration. Gaps remain untracked time, not automatically breaks.
- Summing overlapping durations double-counts elapsed time. Any future totals
  must explicitly define whether they mean recorded time or unique wall time.
- Window titles and meeting descriptions can contain sensitive information.
  Keep the view local; do not transmit or export data as part of this feature.
- A GitLab activity includes an occurrence time and description, but a
  structured commit subtype is not established by that model alone. Its
  available stable metadata and historical records need validation before
  commit-only filtering is implemented.

## Existing Data and Dependencies

- `TrackedActivity` represents system activities, meetings, and tasks with
  event identity and interval. `EndedBreak` is a separate model and includes
  revocation information. `JiraActivity` and `GitLabActivity` carry
  occurrence times and descriptions rather than intervals; GitLab's tracker
  creates commit activity records.
- `GroupedActivity` exposes individual included and excluded occurrences.
  Existing `ISummaryStrategy` implementations and summary semantics should be
  assessed for reuse, but their presence does not establish that they provide
  source lanes, cross-midnight queries, or all required overlap behavior.
- Validate the date-query behavior for every included source before relying on
  it. The implementation must not change existing tracking or summary results.
- Use the existing Windows MAUI/Blazor application and local data; no new
  external service is required. Any additional dependencies need separate
  approval.

## Non-Functional Requirements

- Keep the UI responsive while loading and navigating the timeline. Proposed
  review target: display 1,000 completed occurrences across lanes within
  3 seconds after data has been supplied to the UI on a typical development
  Windows machine; measure loading separately from rendering.
- Provide focused automated tests for overlap, nesting, adjacency, duplicate
  identity, date-boundary clipping, point boundaries, break revocation,
  grouping/source substitution, filter combinations, empty/error states, and
  date changes. Verify keyboard interaction and narrow-window scrolling.
- Preserve existing Insights tabs and tracking behavior. The timeline is
  read-only and must not mutate historical events.

## Out of Scope for the Proposed First Release

- Editing, deleting, or reclassifying recorded events from the timeline.
- Building an LLM grouping provider, category editor, project management, or
  user-configurable key/rule authoring. The grouping contract must support
  such providers later without requiring a renderer rewrite.
- Live ongoing-event updates, multi-day views, zoom, export, and sharing.
- Inferring meeting attendance, attention, productivity, or relationships
  between overlapping events.

## Decisions for User Review

1. Are source, exact-name, and ungrouped modes sufficient initial providers,
   or should a specific key-based or category grouping be included immediately?
2. Is completed history with manual refresh sufficient initially, or must the
   current activity, meeting, task, and break appear live?
3. Should breaks remain visible alongside everything they overlap, as proposed,
   or should a separate net-working-time interpretation also be shown?
4. Is a full local-day axis acceptable, or should the initial viewport focus on
   the recorded working period while preserving access to the rest of the day?
5. Are the proposed initial sources and omission of a combined duration total
   appropriate? How should unavailable historical raw events be communicated?
6. Should text matching against a group label include all its eligible
   members, as proposed, and are OR-within/AND-across filter semantics right?

Implementation and any required domain changes follow only after this
specification is reviewed and accepted.
