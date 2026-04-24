# Opening Hours Details View Redesign

**Date:** 2026-04-24  
**Scope:** `SchedulerWeb/Views/Schedule/Details.cshtml` — Veckoöppettider section only  
**Status:** Approved

---

## Problem

The current opening hours table in the schedule details view has two rows per day:
- Row 1: Day name + 4 fixed period columns (Period 1–4), most of which show "–" for typical schedules
- Row 2: Dense small-font "Inställningar för stängt" block mixing gap settings and default closed settings

This is hard to scan, wastes horizontal space with empty period columns, and makes gap settings (what happens between open periods) difficult to understand.

---

## Goal

Replace the two-row-per-day table with a single-row-per-day table that clearly shows:
1. The day and whether it's today
2. All open time periods in sequence, with gap settings visually embedded between them
3. Default closed settings (message, redirect, clear call) in a dedicated right column

Both open hours and closed settings must be visible at a glance (no hide/collapse).

---

## Design: 3-Column Table

### Column structure

| Column | Content |
|--------|---------|
| **Dag** (100px) | Day name, "Idag" badge if today, "Stängt" badge if fully closed |
| **Öppettider** | Time-range pills for each open period; yellow gap pills between periods showing what plays in the gap |
| **Stängt — inställningar** (280px) | Default closed settings as compact chip rows: message, clear call, redirect |

### Row states

| State | Visual treatment |
|-------|-----------------|
| Normal open day | White background |
| Today | `table-primary` background + `border-left: 4px solid #0d6efd` on first cell |
| Fully closed day | `table-danger` (light red) background |

### Öppettider column detail

- Each active period renders as a green time pill: `badge bg-success` → `08:00–17:00`
- If a `Period_RedirectToNumber` is set for that period, show it inline after the pill in small muted text: `🔀 Via öppet: <code>number</code>`
- Between consecutive periods, insert a yellow gap pill (`badge bg-warning text-dark`) showing the gap settings: message code and/or redirect and/or "Avsluta" if ClearCall is true
- Gap pill only shown if the next period exists AND at least one gap setting (Closed1_*, Closed2_*, Closed3_*) is set
- Gap pill content (items separated by ` · `): message name/code if set (TAS: lookup from playMsgs → "Name (ID)", OAS: raw ID), redirect number if set, "Avsluta" if ClearCall is true
- If day is fully closed (`IsClosed = true`): render a single red pill `badge bg-danger` → "Stängt hela dagen"

### Stängt — inställningar column detail

Three chip rows, always shown:
1. 💬 `ClosedMessageAudioFile` as `<code>` (in TAS mode shows message name; in OAS mode shows ID) — or "–" if empty
2. 📵 Avsluta samtal: **Ja** (red) / **Nej** (green)
3. 🔀 Vidarekoppla: `<code>number</code>` or muted "–"

The label text for row 1 switches on `IsOAS`: "Meddelande:" (TAS) or "Meddelande ID:" (OAS).

### Today detection

Use the existing `todayDow` variable (`(int)DateTime.Now.DayOfWeek`) already present in the view.

### Day ordering

Keep existing `OrderBy(h => h.DayOfWeek == 0 ? 7 : h.DayOfWeek)` — Monday first, Sunday last.

---

## Scope Boundaries

- **Only change** the Veckoöppettider card in `Details.cshtml`
- The "Ändra tider" button in the card header stays unchanged
- The card header (`bg-secondary text-white`) stays unchanged
- `OpeningHours.cshtml` (the edit form) is **not changed**
- No controller, model, or service changes needed — all data is already in `Model.WeeklyHours`
- The existing `@section Styles` CSS for `.opening-hours-table` will be replaced with new styles

---

## Data already available

All fields needed are present on each `OpeningHours` item in `Model.WeeklyHours`:

- `DayOfWeek`, `IsClosed`
- `Period1_StartTime/EndTime` … `Period4_StartTime/EndTime`
- `Period1_RedirectToNumber` … `Period4_RedirectToNumber`
- `Closed1_MessageAudioFile`, `Closed1_RedirectToNumber`, `Closed1_ClearCall`
- `Closed2_*`, `Closed3_*`
- `ClosedMessageAudioFile`, `RedirectToNumber`, `ClearCall`
- `playMsgs` (ViewBag.PlayMessages) for TAS mode name lookup — already injected in the view

---

## Out of scope

- Redesigning the schedule info card, current status card, or upcoming exceptions table
- Redesigning the OpeningHours edit form
- Adding interactivity (expand/collapse, tooltips beyond existing Bootstrap tooltips)
