# Product

## Problem

The official My Renault app sends a remote command (e.g. start climate preconditioning), spins
for about 90 seconds and then reports "no vehicle response" — even though the car obeyed within
seconds. There is no way to stop preconditioning from the app at all. The underlying Renault
APIs (the ones the community `renault-api` project talks to) respond within seconds and can both start
and cancel HVAC.

## User

One person, one car (Renault 5 E-Tech), on a phone, usually indoors a few minutes before heading
out, so the car is warm on arrival (e.g. while walking to a shop's checkout). A convenience app: it
should be quick to use one-handed in passing, but it is not used in the cold at the car.
Technical, comfortable with SSH for rare maintenance.

## Goals

1. Start and stop climate preconditioning reliably.
2. Always tell the truth about what is known: *sent*, *accepted by Renault*, *confirmed by the car*, or *not yet reported by the car*.
3. Show the battery level and range, because they decide whether preconditioning is possible and worth it.
4. Be fast to open and use with one thumb.

## v1 scope

- HVAC status, start (with a target temperature), stop.
- Battery level and estimated range.
- Reserve level and charge limit: show and change them.
- Blocking screen for misconfiguration (Renault settings unreadable, not logged in).
- Installable to the home screen (web manifest only).

## Non-goals (v1)

- Starting or stopping a charge, charge schedules, HVAC schedules, location, mileage, notifications.
- Multiple cars or users, app-level authentication.
- Offline support, background refresh, push updates.
- Light mode, localisation.

## Screen

A single page, single centred column, dark-only, under a "Renault 5" heading:

1. **Battery overview** — a Tesla-like hero with no card: a battery meter, level and estimated range on one row (`85% (241 km)`), a charge-state line, the car illustration, and a caption "Reported X ago · Checked X ago" (the car's battery timestamp, our last fetch). A failed first load offers Retry in place of the charge line; a failed load or refresh shows the "Last check failed" alert above the car. The car always renders, whatever the data state, so the hero keeps its shape. Spec: [`battery-overview-view.test.tsx`](../src/web/src/features/battery/battery-overview-view.test.tsx).
   - **Charge state:** the line always shows, "Unplugged" included, so the hero never changes height. There is no "Parked": Renault reports no such state, and the app would say it while driving. A decorative icon ends the row (none while unplugged).
   - **"X min left" is the car's figure as reported**, rounded up, not counted down and with no "done around" end time: one figure is enough text, it behaves like the official app, and a refresh shows a newer one. A new charge says only "Charging" until the car reports its time ([contract](renault-contract.md#a-charge-in-progress)).
   - **Colour on the meter and icon, never the text:** the meter fills green (`success`) while charging (slowly pulsing) and when charged, otherwise white; the icon is green for charging (still: the meter carries the motion) and charged, warning for a problem, muted otherwise. No warning fill for a problem: a yellow battery reads as low charge. "Plugged in, waiting for power" is muted because a normal charge starts with it, and "Plugged in, not charging" until a capture shows how a tripped home charger reports ([contract](renault-contract.md#charge-state)).
   - **The charge line is muted on purpose:** the meter and the icon carry the state at a glance, the line only spells it out.
   - No action slot in the hero: actions go in the action row below it.
   - The car illustration is Renault's image, kept out of the public repo ([deployment](deployment.md#car-illustration)).
   - No fetch trigger is added for charging; "checked X ago" and the FAB cover stale figures.
2. **Action row** — the car's quick actions as outlined icon buttons, centred below the hero, like the Tesla app's. Climate opens the Start or Stop drawer, whichever the reported state allows; battery levels (the bolt) shows and hides the levels card.
   - **The climate button carries the state's colour and motion:** a muted fan when inactive, a slowly spinning teal (`active`) one when active. Teal rather than Tesla's white, so that the white spinner turning into a spinning fan is easy to notice: that moment is the car's confirmation.
   - **Dimmed means unavailable** (no status), so the busy button is disabled but keeps its full opacity.
   - **The bolt's colour only says whether its card is open** (white) or closed (muted), not the charge state, which the hero shows. It is never dimmed for missing levels: opening the card is what loads them.
   - **Retry stays in the card**, next to the error it fixes: a tap in the action row always means that action.
3. **Battery levels card** — closed on page load; grows open between the action row and the climate card. Two sliders, reserve level and charge limit, and Save. Intent below: [Battery levels](#battery-levels).
4. **Climate card** — display only: the last reported state (Active / Inactive), the internal temperature as secondary info (Renault's word: [why](#open-questions)), alerts, and the times of the car's report and our last fetch. Its fan is a label: always muted and still, so that only the button moves.
5. **Refresh FAB** — bottom-right, refetches battery and HVAC status, and the battery levels while their card is open. It shows a busy icon while any fetch is in flight, confirmation polls included (honest, and the climate card carries the steady progress text), and is never disabled: a tap while busy joins what is in flight and fetches the rest.

Each section loads independently with its own skeleton.

## Climate states

The view tests ([`hvac-button-view.test.tsx`](../src/web/src/features/hvac/hvac-button-view.test.tsx),
[`hvac-card-view.test.tsx`](../src/web/src/features/hvac/hvac-card-view.test.tsx))
are the spec for every state and its copy; the Storybook stories show them. Intent behind them:

- **The status line always shows the last reported state**, also while a command is in flight. Progress ("Sending command…", "Waiting for the car…") takes the temperature's place after it, so the card doesn't change height twice per command; outcomes that need attention go in an alert box below, never in place of the state.
- **Confirmed has no visual of its own:** the state flipping to Active/Inactive is the confirmation.
- **Unconfirmed** keeps the last reported state with a "Not confirmed by the car" warning and still allows repeating the command (commands are idempotent).
- **Failed** (non-blocking error from start/stop) keeps the previous state with a "Start failed" / "Stop failed" alert carrying the error's copy.
- **No status** (first load failed) offers **Retry**, which refetches HVAC status only; the FAB refetches everything.
- A failed refresh keeps the shown status and adds a "Last check failed" alert; "checked X ago" stays the last *successful* fetch.
- The action button keeps its place in every state (layout never shifts under the thumb), and while a command is in flight it is labelled by the command, not the reported state.
- Error copy is one statement per code, reused everywhere, without "try again": what to do next is the user's call.

## Battery levels

The view tests ([`battery-levels-card-view.test.tsx`](../src/web/src/features/battery/battery-levels-card-view.test.tsx))
are the spec for every state. Intent behind them:

- **Each slider spans its own range**, not a shared 0–100%, which would make a 5% step too small for a thumb. The number in the label carries the meaning: 15% sits at the far left.
- **Only "Checked X ago":** the car's timestamp is when the levels were last changed, so "Reported 12 days ago" would read as stale data.
- **Nothing is sent until Save**, which is enabled only for a real difference: an unchanged save may never move the timestamp, so it could never confirm.
- **Edits are per level:** an untouched slider follows the car through a refresh, so a save doesn't send back an old value for it.
- **Closing the card drops unsaved edits**, like Cancel in a drawer: reopened sliders always show what the car reported.
- **The card can't be closed while saving**, and the sliders stay at the sent levels, so the progress (on the button) and the outcome are never hidden.
- **Failed and unconfirmed saves keep the edits**, so Save repeats them.

## Drawers

The drawer tests ([`start-drawer.test.tsx`](../src/web/src/features/hvac/start-drawer.test.tsx),
[`stop-drawer.test.tsx`](../src/web/src/features/hvac/stop-drawer.test.tsx)) are the spec for
content and copy. Intent behind them:

- **A drawer only collects the decision.** It closes as soon as Start/Stop is tapped; every phase after that (sending, waiting, failed, unconfirmed) is the climate card's job, so progress and errors live in one place.
- **Stop asks for confirmation** even though it takes no input: an accidental stop is only noticed at a cold car, and undoing it costs a new start and its confirmation wait.
- **The confirming button sits above Cancel.** The thumb rests on the bottom button, so a stray tap there does nothing.
- **Temperature:** a −/+ stepper, not a row of choices: the default is the last value *sent* from this device (otherwise 21 °C) and changes are usually ±1–2 °C. Cancel discards an edit; reopening shows the saved value again.
- **Low battery warns but never blocks** (see the rejected ideas in the roadmap). The warning shows only when both battery level and threshold are known; while battery is still loading it is absent and may appear later.

## Blocked screen

The view tests ([`blocked-screen.test.tsx`](../src/web/src/app/blocked-screen.test.tsx)) are the
spec for content and copy. Intent behind them:

- **It replaces the whole page** (no cards, no refresh FAB): nothing on the page can work until the fix is made on the Pi.
- **Reload is a full page load**, the only way out. It resets all app state and reuses the page-load fetch trigger, so a still-broken setup shows the page skeletons briefly before blocking again. A button is needed because an installed PWA has no reload gesture.
- **"Deployment guide" links to the guide on GitHub** in a new tab, at the section with the fix, so it is readable on the phone while the app waits for Reload.

## Timing expectations

- Status and battery appear within ~1 s, both cards at once ([measured](renault-contract.md#observed-behaviour)). The first load after a restart, or one that needs a new login token (about every 15 minutes), takes up to ~2 s more.
- A command is sent within one Renault round trip.
- Confirmation typically arrives 10–30 s after sending; the app gives up waiting after 60 s and says so honestly.

## Success criteria

- Starting HVAC from a sleeping car shows *confirmed* within ~40 s in the typical case.
- The app never claims success or failure it doesn't know.
- No fetches happen beyond the explicit triggers in [architecture.md](architecture.md#frontend-data-fetching).

## Open questions

- **The climate card's "Internal" temperature.** It is the cabin temperature at the last HVAC start or stop, so it can be days older than the "last reported" time next to it, and even right after a stop the card can show the old value until the next refresh ([evidence](renault-contract.md#internaltemperature-the-cabin-sampled-on-hvac-commands)). Decide: name it for what it is, mark it as possibly old, or drop it from the card.
