# Development log

## 2026-11-19 — Milestone 1: vertical slice

**Setup.** No earlier God of Accidents project existed anywhere on the machine, so there was nothing to delete. A fresh Unity 6000.6.9f1 URP project was created with the Unity CLI (`com.unity.pipeline` for live-Editor control, plus the test framework).

**Built.**

- **Simulation** (`Assets/GodOfAccidents/Simulation`):
  - discrete-event world with context-keyed determinism and a causal ledger
  - villagers with routines, traits, memories and relationships
  - accidents: trips, spilled cargo, found items, fire and embers, the lantern, the runaway cart, the crow
  - economy, seasons and weather, births, deaths, courtship and marriage, coming of age
  - a seven-invention tech tree, elections and policies, five eras
  - four powers, two challenges plus a sandbox and a bonus world
  - timelines with save/load, replay, branching, comparison and foresight
- **Services:** ad manager with a mock provider, entitlements on a test store, consent-aware analytics.
- **Game** (Unity):
  - procedural terrain, river, waterfall and lake; forests and meadows
  - 15 building types with five house tiers; villagers, animals and crops
  - day/night, seasons, snow, rain and storms, lightning, clouds, fire and smoke
  - stylised URP shaders and post FX
  - orbit/pan/zoom camera for mouse and touch; power gestures
  - full UI: menu, HUD, inspector, chronicle, causal trails, timeline graph, replay, branches, codex, settings, consent, results, glimpse, mock ad overlay
  - synthesised audio and adaptive music

**Verified (evidence, not assumptions).**

- **EditMode tests: 36/36 pass.** They cover:
  - determinism across seeds, chunked vs single advance, and live play vs replay
  - save/load hash and continuation; branching
  - causes always precede effects, and roots are always interventions; no player-caused claims without input
  - pebble → merchant trip → cargo spill, with a counterfactual showing no trip without the pebble
  - gust → forge embers → fire; cart → broken well → repair
  - the Forgotten Genius baseline fails, and the challenge is winnable with one Distract (3 stars)
  - plausible 30-year population and economy
  - ad rules: duplicate callbacks, skip/fail/no-fill/offline, cooldowns and caps, critical-moment and early-session blocks, no consecutive interstitials, ad-free entitlement
  - receipt validation, restore, analytics consent
- **In the running Editor** (Play mode with frames confirmed advancing, screenshots in `Screenshots/`, no game errors in the console):
  - the menu renders over the live valley
  - noon, golden hour, aerial and night views
  - distracting Ambrose near the green causes meetings, the apprenticeship and Wren's spark, live in the HUD and chronicle
  - fast-forwarding about 6 years, Wren invents the Waterwheel; the challenge resolves *Won ★★★* and the results card shows the real causal chain; the village enters the Village Age

**Bugs found by looking at real frames, then fixed.**

- Houses had 2 submeshes but 3 materials, so Unity re-drew the windows with the forge "hot" material and they glowed at noon.
- The water shader had no camera depth texture, so foam covered the whole river.
- The image was over-exposed; the grade was rebalanced.
- Rain was anchored at the world origin instead of the camera.
- The tinkerer's afternoon walk never happened because his work block ran straight to 18:00. The challenge test caught this.
- UI fades used the UI Toolkit scheduler, which fired all at once when the Editor was driven externally. Fades are now frame-driven.

**Web build (WebGL), played in a browser.**

- The first two builds failed. Compilation and then the Emscripten link ran out of memory on this 10 GB machine: "GC heap initialization failed", then the linker exited with no message.
- `BuildWeb` now uses build-time code optimisation, Medium managed stripping, engine stripping and size-optimised IL2CPP. With these settings the build succeeds (33 MB uncompressed, wasm 27 MB).
- Served from `localhost` and played in a Chromium-based browser:
  - consent, the menu, the Challenges list, the Forgotten Genius briefing, the HUD, time controls and the building inspector all work;
  - no console errors.
- Bug found there: General Punctuation glyphs (— – … " " • →) are missing from the runtime font in the web player and rendered as blanks. User-facing strings now use ASCII and Latin-1 equivalents.
- Browser frame rate could not be measured honestly: the browser pane was in the background, where the page is throttled (about 2 fps).

**Player builds: two black-screen bugs found and fixed.**

1. **SSAO.** The template's SSAO renderer feature lost its shader resources in the player build, so URP failed to create its pipeline on every frame. The log filled with 15k exceptions and the first benchmark numbers (about 357 fps) were measuring empty frames. `ProjectSetup` now removes the SSAO feature; the game never used it.
2. **Shader stripping.** URP's scriptable stripping removed every UberPost (post-processing) variant whenever a build ran while the *other* platform was the active target, giving a black world with stale UI. Fixes:
   - both build methods now switch the active build target first;
   - "strip unused post-processing variants" is off, because our Volume profile is created at runtime and the stripper can't see it.

   After the fix, UberPost keeps 720 variants on WebGL (it had 0).

**Player performance (Windows build, measured).** `-goaBenchmark` starts the Forgotten Genius, holds four camera shots (village, close, aerial, fast-forward at "Days" speed) with vSync off, writes frame-time stats to `goa_benchmark.txt` plus a screenshot per shot, and quits. Copies are in `Screenshots/player/`.

| Setup | Average | Median frame | Worst 1% |
|---|---|---|---|
| Ryzen 3 3250U, integrated Radeon, D3D11, 1280×720, "PC" quality | **79 fps** | 12.7 ms | 15.2 ms (66 fps) |

That is a low-end 2019 laptop chip. A shorter 20 s run gave 179 fps average, so expect thermal and power variance on laptops.

**Hosting.** Code is public at https://github.com/brinkliam/god-of-accidents. The Web build is live at https://god-of-accidents.vercel.app:
- it's built with Brotli (35 MB down to 9.5 MB) and committed to `web/`;
- Vercel serves `web/` with no build step and redeploys on every push to `main`;
- `web/vercel.json` sends `Content-Encoding: br`, and the loader's decompression fallback covers hosts that don't;
- checked live: the right headers, Unity starts on WebGL 2, and the consent screen shows over the valley.

To update the site, run `BuildWeb`, then `node tools/web/finish.mjs` (since round 6), copy `Builds/Web` into `web/`, then commit and push.

## 2026-11-27 - Round 3b: a living village, a rebuilt portrait bar, more detail

Branch `polish/round-3b`. Two must-fix problems:
- **A:** the top bar overlapped on a phone in portrait.
- **B:** almost nothing happened unless the player caused it.

**A. Portrait top bar, rebuilt.** Portrait now has its own bar rather than the landscape bar squeezed. Row 1 is a short clock ("Y1 · Spr 1 · 15:10") with the speed name; tap it for weather, population, food and wealth. Row 2 has three 46px buttons with 8px gaps: Pause/Play, Speed (tap to cycle) and Menu. History, Codex, Settings and the optional ads live in the menu. Every UI layer is padded by the page's safe-area insets and by `Screen.safeArea`.

**B. The world lives** (sandbox and bonus worlds; challenges keep their tuned, safer mishaps). Code in `World.Life.cs`.
- **Life events.** About 18 a day, spread across waking hours and the night. They're drawn from 34 templates, each with three or four wordings. Among them:
  - mishaps: dropped apples, runaway animals, a tipped barrow, a fox raid, a lost child (found by a neighbour later), a bee swarm, a fever (with recovery), a sudden shower, night thunder;
  - conflict: a market fight, a lovers' quarrel, a wager, rumours, pickpockets and night thieves (often followed by an accusation), sabotage, family feuds, reconciliation;
  - warmer moments: a proposal, a wedding, gifts, children's games, old tales, a tavern song, barn raising;
  - newcomers: a traveller, settler families.
- **Variety rules.** No template fires twice in a row, none more than twice a day, and no line repeats back to back.
- **Motives.** Grudges build on each other: theft leads to accusation, accusation to rivalry, rivalry to sabotage, and sabotage to a family feud. Each event is recorded as caused by the one before, so the Web of History shows the chain. Tested across seeds.
- **Town days.** Once a day: a fair, a flood, a plague scare or a royal visit. They change plans (everyone gathers on the green, stays indoors, or sandbags the river) and the map: fair stalls and bunting, royal banners, a rising river. They also drop chain-reaction chances (a purse, a tinker's gear, washed-up finds) and can create heroes or scapegoats.
- **Growth.** A settler family arrives on each of the first three days, and travellers trickle in. Births are boosted while the village is under 55 people, and cottages for newcomers go up about three times faster.
- **Energy.** It regenerates per in-game hour (1.6/h for the first three days, then 0.9/h) instead of once a day, and each link of a chain you started refunds 0.5. Tested: you can spend a Nudge every 18 real seconds for two hours.
- **Showing it.** Important events that happen on their own get a news card (with a **Look** button that flies the camera there) and a ping ring in the world.

**Detail.**
- The stylized shader now draws world-space surface patterns, which fade with distance:
  - lap siding on wood walls, block courses on stone, small bricks on red brick;
  - staggered shingle courses on roofs, with per-tile tone;
  - leaf clumps and speckle on trees, bushes, crops and grass blades;
  - patches, blade streaks and speckle on the ground; mottling on rock.
- Cottages gained shutters, a flower box and a stone door step.
- Midday saturation was toned down; it had become oversaturated.

**Measured.**
- Tests: 65/65, including variety, events with no input, growth by day four, grudge chains, one town day per day and energy pacing.
- Five real minutes with no input:
  - 15–17 Chronicle-level events in the simulation tests (three seeds);
  - 17 in the Windows player (4 of them big enough for a news card), roughly one every 18 seconds.
- Day 1 versus day 4 (seed 2026, same camera, `Screenshots/round3b/`): 34 → 42 people, Hamlet → Village Age, five building sites by day four. That run predates the faster cottages; the growth test now requires a finished new cottage by day four.
- Close-ups show the siding, shingles and shutters.

**Checked on a real phone** (moto g 2025, Chrome, 412 CSS px wide: its native width, no density changes, by agreement; the build was served from the laptop over USB). Screenshots are in `Screenshots/phone/`.
- **Portrait:** the rebuilt top bar has no overlaps (clock row, then three buttons). The Goals/Chronicle drawer, slim energy row and four orbs all sit clear of each other. The game runs at full Living speed (2 h 41 min of game time in 65 s). With no input, the Chronicle filled with varied events (apples, a traveller arriving, a new rivalry).
- **Fullscreen:** one tap enters it and the layout refits; Back leaves it cleanly, with no grey screen.
- **Landscape:** the first build gave the phone the desktop layout (clock cut off, energy panel over the Chronicle), because Unity does not report the real pixel density in a browser. The page now sends its device pixel ratio with the safe-area insets, and any screen under 520 CSS px on its short side counts as a phone. Rechecked on the phone: compact layout, full clock, nothing overlapping. The landscape menu column was too tall and was tightened.
- **Also fixed from the phone:** the portrait menu title breaking as "ACCIDEN/TS", and the portrait fullscreen button overlapping dialogs (it moved to the free top-right corner).
- **360 and 390 px:** not tested on the phone (no density change); covered by the 430-wide Windows window.
- **Confirmed on the live site, on the phone, in portrait:** the menu title wraps by word ("GOD OF / ACCIDENTS"); the fullscreen button sits in the top-right corner, clear of the dialogs and the in-game bar.

## 2026-11-23 - Round 3: phones first

Branch `polish/round-3`. Feedback came from a real phone, in portrait and landscape, with a notch.

**Safe area.** The page measures `env(safe-area-inset-*)` and sends it to the game (`SafeArea` message). The game combines it with `Screen.safeArea` (for future native builds) and pads every UI layer, including the top bar, power bar, timeline header and footer. It re-measures on resize, rotation and fullscreen changes.

**Top bar.** In portrait it splits into two rows: the clock, then the controls. The clock is shortened to "Y1 · Spr 1 · 15:10" and can shrink.

**Divine energy.** On small screens it's one slim row: icon, bar and "6/6", with no title. The two optional ad buttons move to the pause menu, where they're also available on desktop. In portrait the row sits on its own line above the four orbs, so it never covers Goals or Drop.

**Web of History.**
- The close button is pinned as its own 44px button in the corner.
- The title row wraps, and the title is shortened on small screens.
- In portrait the side panel becomes a bottom sheet.
- The cinematic bars never show over it.
- The fullscreen button sits bottom-right on landscape phones, clear of the lane labels.
- "Compare with a world where you never acted" runs behind the folding-time overlay and wraps its text.

**Other fixes.**
- The character panel stops above the power orbs on narrow screens.
- The guided moment shows a pulsing "NOW! Distract Ambrose Pell" label above him, on a layer above the HUD. Marker colours stay violet or gold under bloom (they used to wash out to white), and the guided ring is larger.
- The opening shot of Wren is wider and higher, so roofs don't hide her.
- The chain card sits above the energy panel at every size.
- The cinematic bars fire only for big moments at least two links from your act. Meetings and courtships after an ordinary Distract no longer trigger them.
- Rain and snow cost about half as much (and half again on phones).
- When a cinematic drops the speed to Brisk, your speed comes back a few seconds later.
- "First tap ignored": toasts no longer swallow taps (the hint toast after picking a power was catching them). Input also falls back to the generic pointer for the very first touch, and the post-dialog block is shorter.
- The canvas follows the browser's pixel density on desktop at any zoom (capped at 2 on phones).
- The Seed field's label is aligned, and the compare button has padding.
- Drop's aim label uses full names.
- Villagers grow up to 3.1× in the far overview.
- Forgotten Genius: once Wren is apprenticed, a "Skip ahead to the next milestone" button runs the years forward (at most five per press) until her next goal ticks. In the showcase, two presses took her from apprentice to inventing the Waterwheel in Year 7, so the whole challenge plays in under a minute.

**Verified.**
- EditMode tests: 56/56.
- The Windows `-goaShowcase` run at four window shapes: 1280×720, 430×900 portrait, 844×390 phone landscape and the default. Each run plays the whole challenge (guide, Distract, apprenticeship, skip, skip, Won ★★★), the lantern fire with the hero codex, noon and the Web of History.
- Screenshots are in `Screenshots/round3/` (local; git ignores the folder). Several layout bugs were found in them and fixed:
  - orbs splitting into two rows in portrait;
  - the "NOW!" label hidden under the Goals panel;
  - toasts over the clock after the safe-area change;
  - goal rows squashed in phone landscape;
  - a queued codex card showing behind the results dialog.

**Not verified.**
- A real phone, a notch, or fullscreen on a device: none are available here. The safe-area code is in place, but nothing on this machine reports a non-zero inset.
- The final Web build in a browser: the browser pane was not on screen in this session.

## 2026-11-21 - Round 2: readability, layout, the challenge opening, visual moments

Feedback after the first polish pass: about 7/10 visuals, 6/10 gameplay. Goal: 8+ on both. Branch `polish/round-2`.

**1. Readability and aiming.**
- Villagers are chunkier, with a strong rim light for clear silhouettes. They grow with distance from the camera (up to 2.3× when far away), so they stay readable from the god's-eye view.
- Distract and Drop snap to the nearest valid villager within a generous radius (Drop can also land on open ground). A ring and a name label ("Distract Corvin Hale", "Drop beside Wren") show the target before you confirm. On touch it shows while your finger is down, and releasing confirms; a drag is a camera move, never a choice.
- Drag powers: the tap threshold now scales with screen density. A pan with Nudge armed no longer shows a misleading hint.

**2. Small screens.**
- On compact screens, Goals and Chronicle share one drawer with tabs (tap the open tab to tuck it away). It never stacks over the energy panel, and it hides while the top-bar chips are unfolded.
- HUD pills never wrap or clip at 1280 wide: shorter labels ("Food 11d", "Wealth 50%", "Rain soon", "Clearing") with full detail in tooltips.
- The HUD now hides behind every dimmed dialog, not just the Web of History.
- The Web of History button opened normally at both 634 and 1280 wide in this build; I couldn't reproduce the report.

**3. Forgotten Genius opening.**
- After the briefing the camera flies to Wren and opens her card.
- A new first goal, "Catch Wren's eye with something new", is reachable early.
- The headline counts down to Ambrose's afternoon walk.
- When Ambrose is within glimmer reach of Wren, time pauses, the camera follows him, a strong violet marker shows on him and a toast says what to do. This repeats each afternoon until you act.
- Curious villagers now notice a glimmer from 14 paces instead of 10 (the briefing already said curious people notice more). Without that, the moment often didn't happen on day one.
- Test: following the game's own hint within two days starts Wren's apprenticeship and ticks the first goal.

**4. Balance and naming.**
- Hearth sparks can't light a fire in the first three days, and only rarely after (4% plus up to 8% on windy days, was 25-60%). Tested: no natural fires in the first three days across four seeds.
- No two living villagers share a first name, at generation or at birth (deterministic, no extra random draws). Tested across three seeds and 12 years.

**5. Visual moments.**
- Midday: firmer sun, softer fill light, and a grade that adds saturation and contrast and lowers exposure when the sun is high.
- The dramatic moment: when your chain reaches something big (magnitude 3+, or a hero, rescue, fire, spark, apprenticeship or courtship two links deep), the camera swoops low, time slows, cinematic bars slide in and the vignette deepens. It's limited to once every 12 seconds.
- Bigger effects:
  - fires: brighter, wider light and an ember gout when they catch;
  - crashes and collapses: flying debris;
  - a broken well: a burst of water.
- Codex discovered: a gilded card with a shimmer sweep, the discovery count and a golden burst in the world. Turning points and codex reveals queue up and show one at a time.
- The camera's roof clearance is wider and firmer (the first swoop ended beside a wall).

**Verified.**
- EditMode tests: 56/56 (9 new this round).
- Web build in the browser pane at 60 fps, 634×593 and 1280×720 (the pane was in focus this time):
  - the guided opening, snapping, compact drawer and pills;
  - the Web of History button; the HUD hidden behind dialogs.
- New `-goaShowcase` mode in the Windows player plays the round's moments by itself and saves screenshots (kept locally in `Screenshots/round2/`, which git ignores). Seen there:
  - the guided moment on day one at 15:10, leading to apprenticeship, spark, dramatic swoop and codex reveals;
  - the lantern fire put out by a villager (hero codex);
  - the new midday look.
- Dev commands for browser playtests: `unityInstance.SendMessage("GOA", "Dev", "...")`, only when the page URL has `dev=1`.

**Not verified.**
- Phones in the hand: portrait was checked only by emulation in the last round.
- The final Web build after the last fixes: in this session the browser pane was not on screen, so it couldn't run game frames. The same code was checked in the Windows player.

## 2026-11-20 - Polish pass: the first ten minutes

Goal from playtest feedback (rated 4/10): make the first ten minutes exciting and beautiful. Work is on branch `polish/first-ten-minutes`.

**1. Pacing.**
- Ambient mishaps, about seven a day: dropped apples, runaway animals, tipped barrows, arguments, hearth sparks and lucky finds. Each one is an ordinary cause in the ledger, so it can chain into meetings, friendships, rivalries, sparks or fires, and none of them is ever credited to the player. In challenges they stay among adults and drop no gears or books, so the puzzle still needs the player (the Forgotten Genius test caught the first version solving itself).
- Every world opens with a guaranteed small chain. Seen live: "Agnes Thornbury drops a basket of apples" at 07:01, then "Silas Quill and Agnes Thornbury meet", less than a minute of real time after Begin.
- Friendships and rivalries are now Chronicle milestones. Titles use full names.
- Energy: worlds start full and regeneration is tripled. Rewarded ads can't overfill energy, and the button reads "Energy full".
- Opportunity markers flash where a nudge would cause something now: gold for Nudge, violet for Distract. `World.FindOpportunities` is a pure query (tested).

**2. Powers.**
- A single tap now does a Nudge: it rolls the pebble or trinket onto the path of whoever is coming (`SuggestNudgeTarget`; tested to be legal and side-effect free).
- Armed state: a cursor per power, the chosen orb glows and the others dim, valid targets get rings and invalid ones grey rings.
- Hit radii are larger and grow with screen size.
- Feedback: an impact effect per power, camera shake, slow motion while your chain reaction unfolds, a "cause and effect" card when a chain settles, and a bigger codex unlock moment.

**3. Mobile and UI.**
- New WebGL template: the canvas fills the window and follows resize, rotation and fullscreen changes. The fullscreen button calls the browser API directly on the first click. The template also adds a themed loader and saves that persist across visits.
- Compact top bar on narrow screens (tap the clock to unfold the other chips) and a portrait layout scaled for phones. Targets are at least 44px, and text is larger with higher contrast.
- Fixed: HUD showing through the Web of History; the Codex title collapsing in long dialogs; energy above the cap after an ad; the weather label (it now follows the visible sky); duplicate first names. The Codex shows a hint for every undiscovered entry. Locked power slots are hidden until those powers exist.

**4. Visuals.**
- More chimney smoke, sparrows flitting over the green, villagers carrying sacks, baskets and logs, footstep dust, stronger crop sway, and water splashes when fires are put out.
- Colour grading follows the season and the hour: warm golden hours, blue nights, rich autumn, crisp winter. Banners and cards pop in.
- The Web build defaults to Medium quality. SMAA is used only on Medium (none on Low, MSAA on High).

**6. Fixes from review.**
- Presses on UI never reach the world.
- The camera lifts over roofs and holds still while paused.
- Sandbox worlds get optional goals ("First steps") with a toast for each one reached.
- Fast-forward runs on a per-frame time budget. Load, branch, replay and Glimpse show a "folding time" overlay while history is re-simulated.
- The WebGL heap starts at 256 MB and grows to 2 GB (was 96 MB).
- Removed SampleScene, the unused Festival event, the no-op ChallengeCheck task and the unused bonus PlayerPref.

**Verified.**
- EditMode tests: 47/47 (11 new).
- Web build played in the browser pane:
  - opening chain; full names in the Chronicle;
  - tap Nudge (twice); Distract leading to a meeting; the chain card and codex fanfare together;
  - goals ticking with toasts; armed rings; opportunity markers;
  - Codex hints and title; the Web of History without the HUD;
  - compact layout and portrait at 375×812; no console errors.
- Found and fixed during the playtest:
  - no opportunity markers in the opening minutes (rules widened, now tested);
  - Chronicle rows overlapping in compact mode;
  - the chain card overlapping the codex banner;
  - toasts covering the top bar;
  - unreadably small UI in portrait;
  - the fullscreen button covering an orb on phones;
  - mishaps in the wrong timeline lane.

**Not verified.**
- Real fullscreen: the button's request fires on the first click, but the desktop app's browser pane never grants fullscreen.
- Web frame rate: during this session the pane was throttled to about 1 fps even for an empty page (window not focused). The old live build measured the same, so it's the environment, not the build.
- The camera-over-roofs and paused-camera fixes are in code but haven't been seen in a screenshot.
- Midday still looks pale; the Milestone 1 noon capture is the same, so this isn't a regression, but it's worth a look later.

**Known limitations / next.**

- The turning-point banner fix (frame-driven fade) has not yet been confirmed in a screenshot. The Editor session closed before the capture.
- Browser (WebGL) frame rate is still unmeasured: it needs the page in the foreground. The Web build renders and plays.
- The "Mobile" quality level (used on WebGL) gets fewer post effects; depth of field is off there by design.
- Not built yet (later milestones):
  - advanced powers (Delay, Redirect and others), hidden until they exist
  - a world map with 2-3 locations reusing the same powers, each with a signature accident (step 5 of the polish brief, deferred by request)
  - multiple settlements, trade and war
  - eras beyond the procedural house tiers
  - daily and weekly seeded challenges
  - native AdMob, Unity IAP and UMP integrations (need your accounts; see MONETIZATION.md)
  - Android and iOS builds; iOS needs a Mac
- Art is procedural low-poly by design, not placeholders, but there is room for richer detail: roof textures in geometry, more building variety, villager faces and clothing.

## Round 4 (2026-12-18/19): fixes from play, then an art and farming pass

**Fixes (live 2026-12-18).** The fullscreen button hides whenever a game panel is open (the page is told through a small jslib), so it never covers a close X. Every pop-up card (news, chain reaction, turning point) has an X, and Settings has a "News pop-ups" switch. Sandbox goals are now a ladder of twelve, and the next one always says how to do it.

**Art pass.**
- Instanced drawing was missing from every build: trees, meadow grass, flowers, rocks and crops never rendered outside the Editor. The build stripped the shader's instancing variants because no saved material asked for them (the materials are made in code). `GraphicsSettings: m_InstancingStripping` is now "keep all". This is the biggest visual change in the round.
- Smoke: chimney, fire and dust particles use eight painted puffs from Kenney's Smoke Particles (CC0), one picked per particle, turning slowly.
- Ground: greyscale detail from two Poly Haven scans (grass, cracked earth; CC0) multiplies the stylized colours near the camera and fades with distance. The palette stays the game's own.
- Fields: wheat, corn, barley and cabbages in rows, with five looks a year (sprouts, young, tall, ripe, stubble with stooks). The fields are bare in winter.
- Licences are in `docs/ASSET_LICENSES.md`.

**Farming and purpose.**
- Harvest weeks (summer days 5-7, autumn days 1-4): after work, farmers carry a sheaf on the shoulder to the barn and set it down. The barn yard shows one stook for every two days of food in store.
- Winter: farmers push wooden ploughs up and down their fields (they used to wait in the barn).
- Less wandering: field work follows the crop rows, a couple of metres at a time; chats are small circles; idling and trading mostly stand still. Only play and festivals roam.
- New test: `FarmersBringTheHarvestToTheBarnAndPloughInWinter`. 66/66 pass.

**Checked:** Windows showcase at 1280x720 (`Screenshots/art-pass`): day 1, harvest fields, harvest barn, winter ploughing.
**Not checked:** the art pass on the phone, and the frame rate on the phone now that foliage really draws (it adds GPU work).

**Walking around buildings.** Walks used to go straight between path points, so villagers cut through houses (about half of all walks crossed one). Every walk is now bent around any building in its way, a metre clear of the walls, the short way round, and still ends at the door. A grid of buildings with cached rotations keeps this cheap: 9 s of a 102 s, 30-year simulation. New test: `VillagersWalkAroundBuildingsNotThroughThem` (two days, every walk checked). 67/67 pass.

## Round 5 (2026-12-19/20): every goal has a way to reach it

**Android test build.** `God of Accidents > Build Android (APK, test)` makes a debug-signed ARM64 APK (`com.brinksoftware.godofaccidents`, min SDK 26, IL2CPP, Vulkan then GLES3). It built (29 MB) and is not installed yet. It is not for the Play Store: that needs an upload key and an AAB.

**Goal audit.** A bot plays each sandbox goal on three seeds, using only the moves a player has (`Tests/GoalTests.cs`, report in `Logs/goal-report.txt`). Romance, friendship, a spark and an apprenticeship could not be caused by any power: they only happened by chance.

**New power: Beckon (key 5, cost 2).** Tap one villager, then another within 60 m. The first walks over and they talk. Strangers meet; meet again and they become friends. A Curious youngster meeting the tinkerer or a scholar gets a spark and maybe an apprenticeship. Singles of about the same age can start courting. Villager cards now show "Married to X", "Courting X" or "Single". The starting village had no two singles who could court, so the romance goal was impossible. The sandbox now starts with Bryony Thornbury (18) and Jory Pell (20) alongside Rafe Brack (17). The challenges keep their cast.

**Chain reactions you can actually start.**
- A hero who stamps out the lantern, or leads a bucket line, is toasted at the tavern that evening (or the next).
- The first day of mending the well, or rebuilding after a fire, is now news, and the finished building follows from it.
- A broken well goes to the front of the repair queue.
- A gust fans any fire it blows over (faster growth, spreading its way), and a burning building throws more embers than a hearth.

The hints now say exactly what the tests do:
- Three links: the lantern in the evening, or the cart and the next morning's mending.
- Six links: the lantern on a dry night around 11pm, then a Gust from the tavern toward the nearest cottage.

Rain damps fires, which is why the six-link hint says a dry night.

**Fixes from play.**
- Windmill sails no longer float over the field before the windmill is built.
- Villagers no longer walk through the back of the tavern. Path junctions that sit inside a wall are walked past, not into. A detour that's blocked by the next building finds the shortest clear way round all of them, cached per building layout.
- Web of History labels no longer overlap. Only the labels that fit are drawn (your interventions and the biggest events first), each on a dark backing, and they flip left near the edge.
- The Forgotten Genius: new walking routes let Wren stumble on a dropped book and gear and invent on her own, which broke the challenge's premise. In that challenge every spark must now trace back to you.

**Tests: 92/92 pass** (26 of them are the goal bots: 3 seeds each). The 30-year test takes 145 s.

## Round 6 (2026-12-21 to 28): mischief first, and a game that is nicer to look at

**Continue hung (player report).** Loading lived the whole history again inside one frame, and round 5's walking had made a year about ten times slower. Worlds are now saved whole (`World.Snapshot.cs`, `EveryFieldSurvivesASave`), paths are fast again, and whatever takes long runs in steps behind a page with a moving bar and a Stop button. An old save is lived again once and then loads quickly.

**Mischief first.** The game had consequences but too little to do with your hands.
- Seven things in the village only need a push: barrels, beehive, goat gate, melon stall, washing line, shop sign, chapel bell. A gold number shows how many people each would catch right now.
- Mishaps in quick succession are a run; runs multiply points, points raise the rank, ranks bring six miracles (frog rain, dance fever, coin shower, tremor, falling star, stampede).
- Villagers have wishes. There are three tasks a day with a chest, a daily gift, and every village morning *The Thistlewick Gazette*, with a photograph, stars and yesterday's score. A button sleeps through the night.
- A new player's first minute is a guided barrel run that is sure to work: the simulation is exact, so the opening is tried on a copy first.
- The first miracle falls on the fair. It used to fall wherever most people stood at one o'clock, and in about half of the twenty starting villages that was three to five people out in the woods or the fields. Now an hour flies by while the camera goes to the green, and it rains frogs on 15 people or more.
- The camera follows a prank and stays where the people are.
- The codex is an album of 34 medals, dark outlines until they are found, with a hint for the next one.

**Powers that do what they say.** Every goal is tried by a test that only presses what a player can press. That found three old faults:
- One beckon in four led nowhere: the walk was reckoned with a speed nobody has, and whoever was waiting had left again. Now more than 99 in 100 end in a meeting, the one who was called hurries, and bringing the same two together again gets likelier to spark something.
- Pebbles often rolled where nobody walks. A push that would be wasted now says so and costs nothing.
- Courting and dice are for grown-ups of 18 and over.
- The first village of a new player is one of twenty that were picked out of 900 for the best first prank.

**Nobody loses a village.**
- There used to be one place for everything: starting a challenge or a new world wrote over the village somebody had been living with. Now there is room for three villages, and every challenge and bonus world has a place of its own. "Your worlds" lists them; a fourth village asks which one makes room.
- The game saves every 20 seconds instead of every minute, and at once at the morning paper, in the pause menu and when the page or the app is left. Closing the page used to cost up to a minute of play.
- Behind another tab or app the web version now waits in silence. It used to go on living, music and all.
- A game left open overnight brings the new day's gift and tasks by itself. They used to come only after "Continue".
- Whoever left on the last card of the introduction, or ignored it and simply played on, began everything again the next time, village and all. The introduction now counts as done when that card appears, steps aside as soon as somebody would rather play, and only begins again while there is nothing to lose (`Opening.WorthBeginningAgain`).
- After a won challenge "Keep living in this world" brought the results back twice a second. Now it is "Back to my village" or "Look around".
- The X on that page closed it and left the village standing still, with powers that no longer answered. It now means "Look around".

**A smoother start.**
- A new visitor goes straight to the title and the first prank. The questions about statistics and ads come after the first game; until then the answer to both is no.
- Leaving in the middle of the introduction and coming back begins it again. It used to show a page of text instead.
- Leaving the introduction for a challenge crashed the challenge. Every way into another world now drops what belonged to the last one.
- Escape and the back button of a phone close whatever lies on top.
- The web page told the game about a phone's notch before the game could hear it, so that buttons lay under the notch until the phone was turned. Now it waits for the game to be there.
- On the web the Unity logo is gone (optional since Unity 6). The loading page makes way as soon as the first picture is drawn. Sounds are made in portions of a few milliseconds: the music used to freeze the first ten seconds four times.
- Whoever came for the first time also waited until the browser had built 23 to 41 graphics programs, one after another. The page now has them made while the game is loading: the title is there about two seconds sooner at phone size and one and a half at computer size (this computer, 30 Mbit/s, empty browser).
- Somebody who came back within an hour of a release could get old and new files mixed. Their addresses now carry a stamp.
- Whoever gets the link sent sees a picture of the village and one sentence (`web/preview.jpg`, made by `tools/art/make_preview.py`), and the browser's tab shows a barrel.
- An ad is only offered when its reward would be of use. In a challenge, where a daily gift would be half wasted, it waits for the village.

**Looks.** Villagers with real bodies and movements (CC0 sources), new grass, trees, bushes, flowers and river, pigeons, own lettering, calmer colours, bright nights, pale mornings and golden evenings. A new loading page: the barrel is the progress bar, and somebody stands at the end of it.

**A meadow for phones.** Phones start on Low, and Low has no standing grass, so no phone showed the new meadow: only a flat green. Now the blades are painted on the ground itself, in two sizes, on every setting. At phone size in this computer's browser the game keeps its 60 pictures a second with it, at about 7 ms of work for each. Lanes, paving and fields end between the blades, and the first snow settles there. Letting each phone find out by itself whether it can draw standing grass was tried too and left out again: on top of the painted meadow it hardly shows.

**Made readable.**
- One pop-up at a time, in one place; each can be closed. Short messages sit at the bottom on every screen, clear of the words that rise from the people. The hint of a power goes when another one is picked.
- Shouts and gold numbers never lie on top of each other. Two toys close together in the picture used to hide each other's number.
- The full-screen button only shows on the title, where nothing lies under it. It used to cover the close button of the web of history.
- The web of history shows a band for how much went on (gold is your doing) and dots only for what matters; more appear when you zoom in. After nine years it used to be a grey wall. The comparison under it scrolls instead of printing its rows on top of each other.
- Tapping a dot in the web of history tells how it came to pass and what came of it. Dots are easier to hit with a thumb.
- The camera looks for open ground as well as a free view, past houses and now past trees too, and every day begins at the square.
- On a phone held sideways the card about the first miracle lay on the people it told you to tap. It stands at the side now. The biggest words no longer run into the counter of the run.
- Windows with something to read are solid, and while a loading page comes and goes the words under it are gone.
- Pigeons no longer blink when one of them lands: for one picture its height was not a number, which could hide the whole flock.
- A page about a villager keeps them in view above it and tells how often they have been knocked over.
- Finishing the first goals leads on to daily tasks and the next rank, so there is always something to aim for.

**Ads (test stand-ins only).**
- Two new places: double the morning paper's points (rewarded), and an interstitial after a paper, from the third one on.
- Two old places never got their turn: after a victory and on the way to the menu the last chain was still "recent", which counted as a critical moment. Both are breaks by themselves and count as such now.
- Nothing is loaded or shown before the question about ads has been answered. Somebody who asks for a rewarded ad earlier gets the question first and the ad right after it.
- The general limits still hold: 4 minutes apart, none in the first 3 minutes, 3 per session.

**Tools.** `Game/Core/Remote.cs` plays the real game without a window from a text file and takes pictures at any phone size. `SimBench` measures the simulation and prints fingerprints. `tools/web/finish.mjs` plays through a finished web build on an invisible phone and an invisible computer, lists its graphics programs and times a first visit.

**Checked.** 132 of 132 tests; one of them lives through thirty years, and its time limit went from 180 to 900 seconds. The web build (12 MB) was played by taps alone from an empty browser at 412×915: the first prank, leaving in the middle, the introduction again, the first miracle at the fair, leaving on the last card, the gift, Continue after a reload and from the menu. The introduction was also played at 760×360 and 1280×720. No errors in the browser's log. On this computer (Ryzen 3 3250U) that is 55 to 60 pictures a second at phone sizes and 56 at 1280×720. On a first visit (30 Mbit/s, empty browser) the title came after 11 seconds at phone size.

**Not checked.** Nothing of this round has run on a real phone yet: not its speed, not how evenly the pictures come, not the back button putting the app away. No Android build of this round exists. The graphics programs made while the game is loading have only been tried in one browser (Edge) on this computer.

## Round 7 (2026-12-28): Rush, one round against the clock

The village asks for a quarter of an hour. Rush is for two minutes: 75 seconds, every toy ready, and "Again".

**How it goes.**
- "Today's Rush" is on the title, right under "Continue", and on the morning paper, for everybody who has played the first prank. On the title it says "NEW" until the day's village has been played, and then shows the stars of the best round.
- The village is the same for everybody on one date: 36 of them take turns, each at a busy hour of a dry day. Two days in a row differ in season and miracle, and every miracle comes up in every season. Everybody has the miracle of the day, also those whose rank has not opened it yet.
- Nothing moves until the first prank. That starts the clock. Points, runs and miracles count as in the village; energy comes back every three seconds, and a toy is ready again as soon as its prank is over: after 15 seconds for most of them, 28 for the melons, 42 for the goats, who have to come home first. A run buys a second when it reaches 5 mishaps and another at 12.
- The clock counts the village's time: a pause, an ad or a slow phone costs nothing. When it has run out, what is under way may still arrive.
- The numbers at the edge of the screen show up to four pranks out of view (two in the village), even one that would catch a single person, and a tap sets them off at once while the camera follows.
- The page at the end counts the points up, gives one to three stars, says how many points are missing for the next one, and shows the best of the day and the best ever. "Again" works from the first moment and is the biggest button.
- Points count towards the rank: a twentieth, and at most 6,000 a day. A good day in the village brings several times that.

**The player's own village is left alone.** A round has a score sheet of its own, is never saved, and changes nothing in the village: not its day, its tasks, its miracle bar or its place on the shelf.

**Ads (test stand-ins only).** "+30 seconds" once a round, with full energy, every toy ready again and people near them. Between two rounds there may be a break when somebody presses "Again", from their third round on, within the general limits and never after a round with a rewarded ad.

**Setting the stars.** A pretend player (`Pretender`) played 168 villages at eight hours of the day, quickly and slowly, carefully and not: about 7,800 rounds. From them come the 36 villages. There, somebody who is quick and mostly takes the best there is makes 73,000 points on average, somebody who takes it easy 57,000, and somebody who has to look for everything first 34,000. The third star asks for nine tenths of the first of these, in each village by itself, and the second star for a little less than half of that. So the first of them gets three stars in five rounds out of six, the second two stars and now and then three, the third two or one.

**What went wrong on the way.**
- The first miracle bar filled so fast that a good round had six or seven miracles. Now it is two for somebody slow and five for somebody quick.
- Somebody quick had nothing to tap for a fifth to a third of a round: the toys were resting, or stood ready where nobody was. The points did not show it, counting the idle seconds did. Since every toy goes again as soon as its prank is over, a good player waits 7 seconds instead of 16. The stars were measured again after that.
- On a real phone page it was still 16. The pretend player sees every toy, a hand on a phone held upright only the few in view, and the edge of the screen kept quiet about toys with a single person near them. Against the clock it shows those too, and in two rounds of the finished build 1 and 5 seconds were left.
- "Always dry" was only true in the morning: one of the village's small everyday events is a sudden shower, and it fell into twelve of the thirty-six rounds. A test found it the first time it ran.
- "+30 seconds" began right after the last push of the round, with every toy resting and next to nothing to do. Then the toys were ready, and it could still begin without a single number: everybody lay on the ground. Now the village lives on behind the page until people are near the toys again, and the thirty seconds begin with all of it in view. (The first rule for that asked for more than one of the villages could give. The new test found it, and it now runs in all 36, right after a tremor.)
- With one more button, the title no longer fitted on screens that are wider than high. The four small ones stand in pairs there.
- The gold numbers at the upper edge knew nothing of the new card and of the counter of the run, and sat behind them. On a phone held sideways that was the best number of the whole start, under the words "Tap a gold number". Now they keep beside them, or below them on a phone held upright. The short messages at the bottom did the same to the numbers at the lower edge, which now stay above them, in the village as well.

**Checked.** 159 of 159 tests, 27 of them new: the clock, the points, the stars, the village of the day, the cap, the 30 seconds more, and that the player's village is byte for byte what it was. The people live exactly as before (the fingerprints of SimBench are the same). The finished web build (12 MB) was played with real taps at 412 x 915, 760 x 360 and 1280 x 720: from the title through whole rounds, the end page, the 30 seconds more, "Again", pause and settings, back to the title and into the village, whose day and place on the shelf had not moved, and which had won nothing but the points for the rank. No number lay under anything. On a quiet computer the phone size drew 51 pictures a second all through a round (one build earlier), and the longest stop was a tenth of a second.

**Not checked.** A real phone, and the Android version. Nobody has listened to the two new sounds (the tick of the last ten seconds, the bell at the end); they have only been measured.

## Round 8 (2026-12-28/29): hands on

The last two rounds had made the village livelier and the player idler: more people, more pranks, more numbers, and in the end all there was to do was to tap the numbers. This round gives the village back to the player's own finger. It is about everything that was "tap it and watch", not about one thing.

**How it goes.**
- **Whatever is loose is taken hold of.** A pebble or a barrel rolls along under the finger, from one end of the valley to the other if somebody likes: near the edge of the picture the village moves along. Melons, bedsheets, the beehive, the shop sign, the tavern lantern and whatever people have lost are carried a little above the finger, with a ring on the ground below. Letting go in the middle of a movement throws them.
- **They do what such things do.** A pebble skips over the river, a melon bursts and leaves a slippery patch, a sign sails like a plate, a sheet comes down on somebody's head, bees come out where the hive lands and then go after the finger. A lit lantern sets fire to what is beside it. What rolls away is counted in metres, with a record for rolling, throwing and skipping.
- **What is fixed is pulled, swung or shoved:** the bell rope, the goat gate (the four goats then run after the finger), the hay cart.
- **What the finger is on is what it means.** On the picture of somebody it means them, on the picture of a house it goes up the wall and over the roof with whatever it holds. Nothing that is held is ever out of sight.
- **What has come down already can be taken as well,** and what is left of a stack tumbles when something rolls into it. Loose things knock each other away like marbles, and a tremor makes them hop.
- **Powers stay under the finger.** The wind is swiped. The light is put down beside somebody and led about, and they follow it, to somebody else if it goes out there. The crow comes to the finger and lets go where the finger does.
- **Miracles are led.** The rain of frogs falls where the finger is, everybody runs after the silver, the dance goes through the village in a line behind it, and the herd gallops after it. The star hangs over the finger until it is let go, and the ground grumbles under it.
- **The screen is quiet.** In a village of one's own there are no gold numbers and no rings any more. As long as something is in the hand or in the air no card comes up, the open one goes away, and time goes by slowly enough to follow it all.
- **The first minutes** begin with a finger on a pebble, then something to pull off and throw, then a rain of frogs to lead about. A pebble that goes past everything lies in its place again for another try. The first goals are for the hands as well: bowl three people over with one push, let the goats loose on somebody, grab six kinds of things. Somebody who already has a village gets one page that says what is new.
- **The camera stays where the player is playing.** It used to swoop to every drama. Now it only goes when the place can't be seen already and the hands are still.
- **In the two challenges** the finger pushes the pebble itself as well, instead of choosing "Nudge" first. It goes as far as a nudge always did, it counts when it is let go, and pushed back to where it was it costs nothing.

One push is one act, however many people it bowls over, and it costs nothing. Everything that comes of it is recorded as before, so histories, replays and what-ifs still hold. Villages from before open as they were.

**What stayed as it was.** Rush is built around the gold numbers: its buttons are put away until it is played by hand as well (`Rush.Open`).

**What went wrong on the way.**
- A page about a chain reaction came up over the hay cart while it was still being pushed. Now nothing comes up as long as the hand is busy.
- Four goats led round a corner could stand behind a building for ever when they were let go. They now go home round the houses.
- What the wind had knocked over could not be picked up, and a stack with one barrel missing let the next one roll straight through it: the hand only knew things that were in their place.
- Somebody led by the light towards the other bank walked into the river. They take the bridge.
- A finger that pushed the first pebble across the picture of the barrels went past them, because the ground under it lay two metres behind. The pebble rolled on, the lesson waited for a hit that never came, and that was the end of the first game. This one led to the rule about the picture under the finger.
- The lantern jumped onto the tavern's roof as soon as it was carried under the porch: the roof was a box with a margin all round. Roofs, porches and awnings are now as high as they are drawn.
- A cart that was pushed down the lane broke on the corner of a cottage while it was still in the hand, and a bedsheet that missed everybody stood upright in the grass like a card. The cart now takes more than a corner, and the sheet lies down.
- A pebble swept across the village in one quick swipe stayed behind the first house in the way, pressed against its wall, because the finger was past the house before the pebble had got there. Slowly it had always worked. A test found it. Whatever is held now goes up the wall and after the finger, goats run round the house, and bees fly over it. The market came last: between two of its stalls nothing is drawn, and still its counters are in the way.
- Somebody who tripped over a pebble got up right beside it, tripped again with the next step, and so on until the evening. The version before did that, too; with pebbles pushed about all day it would have been everywhere. People now step over a pebble they have found, and a day later everybody knows where it lies. It came to light because a test asked whether everybody gets up again.
- The very first pebble lies close to the edge of the picture, and taking hold of it pulled the village away sideways before anybody had pushed anything. The edge now pulls only once the finger goes there.
- After a tremor the camera left twenty people on their backs for one melon that rolled past them.
- The metres beside a pebble pushed up the picture stood behind the goal at the top, every time. Up there they stand beside it.
- In a computer's browser the picture stood still for half a second when a whole crowd had something over its head: Unity makes a bigger graphics program there for every 32 more of a kind. The page now has every size of the small ones ready beforehand (`tools/web/finish.mjs`). Phones have one size for all.

**Checked.** 190 of 190 tests, 31 of them new: what can be held and what a hit does to people, how things roll, skip, go up a wall after the finger and knock each other away, the miracles that are led, and that a history full of throws is lived again exactly. The people live exactly as before (the fingerprints of SimBench are the same). The finished web build (12 MB) was played with real touches at 412 x 915 and 760 x 360, and with a mouse at 1280 x 720: each time the first minutes, from the title into the free village. At phone size came everything else: a pebble right across the village in one push (63 metres, and 147 on the wide screen), a barrel, a melon, a bedsheet, the beehive, the lantern at night, something lost, the bell, the goats, the hay cart, wind, light and crow, all six miracles, two fingers for the camera, an evening, and the paper the morning after. A village made with the version before opened with the page about what is new, was played in, and was still there after a reload. While something was held or led, the phone size drew 52 to 59 pictures a second on this computer, and the longest stop was a seventh of a second. What the build plays was recorded and measured: nothing clips, and no sound gets stuck.

**Not checked.** A real phone: neither how it feels under a thumb, nor how fast it is there, nor whether an iPhone's browser leaves a finger alone that stays down for seconds (the page asks it to). The Android version. Nobody has listened to the new sounds yet (rolling, the whip of a throw, the splash).

## Small repairs (2026-12-29)

Five flaws in the village that had been noticed while Rush was built. Each of them was looked for everywhere else, too.

- **The village keeps its day.** The points and the longest run for the next morning paper were kept with the player, so a look into a challenge or a bonus world began them again with nothing. Looking into another timeline did the same. Now every timeline keeps a day of its own and saves it (`DaySheet`). A village saved before that takes its day over from the profile.
- **What an ad has earned stays where it was earned.** A glimpse that had not been used yet went along into the next world, and closing the game lost it. An extra timeline was lost as soon as somebody left the village. Both are saved with their world now and wait there. Whoever chooses a power while a glimpse is waiting is told so, because by then it may have been waiting for days.
- **A glimpse only looks.** With one waiting, the wind already carried things off while the player was still being asked whether they wanted it, and a miracle came down small, because it waited for a finger that never led it on. Now nothing happens before they say yes, and then it happens just as they saw it.
- **An ad that gave nothing uses nothing up.** Closing an ad early counted like watching it: its pause began, its limit went down by one, and its button stood there without doing anything, for a minute in most places and for the rest of the day in some. Now the offer simply stands. An ad that would not play rests for 30 seconds and counts for nothing either, and that goes for the ones between two games as well. All ad buttons are made in one place (`Offer`), which takes them away for exactly as long as they would do nothing. And what the game answers to a button on a page now stands in front of that page. "Closed early, so there is no reward" had been lying behind it.
- **Larger text is larger everywhere.** One rule gave every text the same 17 px: "Distract" and "Miracle" hardly fitted their buttons, and most headings became smaller than they are without it. Now every size in the style sheet has a larger one of its own. The words on the timeline's chart, which paid no attention to the setting, grow as well. Long first names (Gwendolyn) ran over the edge of the wish button even without it. They fit now. So do the titles of the high ranks: from "God of Accidents III" on, they had been cut off in the middle of a letter in the badge at the top on every phone, and with larger text "Dread Coincidence" was, too. The badge grows with its words now, up to the clock. And in every row the long words on the left are broken now, where they used to push the time or the number at the right end out of the page (in the web of history even without larger text).
- **The list of miracles lies on nothing.** On a phone held sideways its six rows reached up over the rank. There it has two columns now. And nothing lies on the list: the card about a new rank, which says "a miracle is ready", goes when the list opens. The same was found in six more places. Held upright, the name of a third timeline lay on the web of history, and a hint of two lines touched the button of the miracle that it is about. Held sideways, a card with a wish lay on the open drawer. Now the cards wait until it is closed. And in the drawer itself the goals lay on the tabs, so that nobody could go to another one or close it there: the tabs keep their height now, the drawer may be as high as there is room above the buttons, and goals that are longer still can be scrolled. A card at the top (a new rank, a turning point, a page of the codex) makes way for whatever is opened under it, be it the drawer, a page, the web of history or a villager's, and none comes up there for as long as it is open. If nobody has had the time to read it, it comes again. In the web of history, names of events lay on the names of the lanes. On a computer, the chronicle was left with a heading and no room for an entry, or with a stub of a few pixels. It is gone now until an entry fits.
- **A button shows what it stands for, whatever else is open.** While the drawer, a villager's page, the list of miracles or a chosen power was in the way, the button of a wish seemed to do nothing: its card was there already, waiting behind them, and the press that was meant to show it closed it unseen. Now what was asked for last comes up, and what would hide it goes. What counts is what could be seen when the finger came down: a press that begins by closing the list of miracles brings up the card behind it, and must not take it for one that was there before. The list of miracles used to open on top of a villager's page. On a phone it closes the page now, on a computer it stands beside it. Short messages keep clear of the open drawer as well, and no card looks out from behind a page any more.

**Checked.** 197 of 197 tests, 7 of them new: a day goes with its world and with each of its timelines, a village saved before that finds its day in the profile, a save knows which world it belongs to, ads that were closed early or would not play use nothing up, and the style sheet itself (every text gets larger, and none smaller). In the running game every page was looked at in the sizes of a phone held upright (412 x 915) and sideways (760 x 360) and of a computer (1280 x 720), each with both text sizes, and the layout check finds nothing that is really there any more. The drawer, a villager's page, a chosen power, the list of miracles and a wish were also opened in pairs, in both orders, in all six of these layouts. All 120 first names were measured on the wish button, and the titles of the high ranks in their badge. The goals were scrolled with a finger (`swipe`, new in the remote control). With the test ads, all ten places that offer one: closed early, asked for again at once, and watched to the end. A glimpse that had been earned in the village was not there in a challenge, was still there in the village after the game had been closed and opened again, and could be used once.

**The finished web build** (12.7 MB) was played with real touches at the same three sizes: somebody's first minutes, a whole village with its goals, wishes, miracles and pages, a challenge and a bonus world and back, ads closed early and watched to the end, and the codex, the web of history and the morning paper with both text sizes. That was worth it: the first build made for it showed two flaws that the editor had not. With the list of miracles open, the wish button did nothing in four of six tries, because a finger stays down for a moment, and a press of the remote control took no time at all. And the card about a new rank lay on the open drawer. Now a press takes a tenth of a second in the editor as well, and in the second build every press from 40 to 600 milliseconds does the same. A village made in the version before opens in this one as it was, with its people, its history and the points of its day, and is still there after a reload. It draws as many pictures a second as before.

**Still open.** When the first miracle falls, the whole village should be at the fair. If somebody has thrown something just before, as the card asks them to, the green is empty: `TickLesson` goes on with the time of the lesson before, so the six seconds in which time may fly are over at once. With the button "Next" it works. The version before did the same.

**Not checked.** A real phone. Real ads, and how long an ad network takes until the next one is there.
