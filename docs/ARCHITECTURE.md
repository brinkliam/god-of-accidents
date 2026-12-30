# Architecture

## Engine choice: Unity 6 (URP)

| Need | Unity 6 URP | Three.js / R3F | Godot 4 |
|---|---|---|---|
| Stylised 3D quality, shadows, post FX | strong, with custom HLSL | good, but lots of hand-built plumbing | good |
| Android and iOS export | first-class | needs wrappers (Capacitor etc.) | good, weaker iOS tooling |
| AdMob, mediation, platform IAP | official plugins (Google Mobile Ads Unity, LevelPlay, Unity IAP) | web ads only, no AdMob in a browser | community plugins |
| Browser playable | WebGL / WebGPU build | native | web export |
| Tooling on this machine | Unity 6000.6.9f1 + Unity CLI with live-Editor control | Node | none installed |

Unity wins on the commercial requirement that matters most here: native AdMob and store billing on Android and iOS. It also still ships a browser build, and the Unity CLI lets the Editor be driven, tested and screenshotted from the command line.

## Layers

```
GOA.Simulation  (pure C#, no UnityEngine)   — the world, causality, timelines, challenges
GOA.Services    (pure C#, no UnityEngine)   — ads, purchases/entitlements, analytics
GOA.Game        (Unity)                     — rendering, camera, input, UI, audio, bootstrap
GOA.Editor      (Unity Editor)              — project setup and builds
GOA.Tests       (EditMode NUnit)            — simulation + services tests
```

The simulation knows nothing about rendering. The view reads world state each frame and interpolates continuous time. Player input reaches the world only through `GameSession.Act`, then `Timeline.Act`, then `World.Apply`.

## The simulation: a discrete-event world

- **Time** is whole simulated seconds. A day is 86 400 s and a year is 28 days (four 7-day seasons), so a lifetime fits in minutes of play.
- **Event queue:** a binary heap ordered by *(time, insertion sequence)*. Villagers schedule a `Decide` when each activity ends. Walking, encounters, fires, the runaway cart, the crow and the daily tick are all tasks too. Fast-forward simply processes more tasks, so speed never changes outcomes.
- **Layered fidelity:** individuals are event-driven, not updated every frame. Walking positions are analytic along road polylines and rendered by interpolation. Economy, aging, births, deaths, inventions and politics run once per simulated day.
- **Encounters are geometric, not dice:** when someone starts walking, their route is tested against pebbles, dropped items and glimmers. If the route passes close to one, an encounter is scheduled at the moment they arrive. Moving a pebble re-checks everyone currently on the road.

## Context-keyed randomness (the key to honest causality)

Every random decision is `Hash(seed, context…, purpose)`. Examples: weather is `(day)`, a trip is `(citizen, time, pebble)`, a birth is `(day, mother)`. Nothing draws from a shared stream. As a result, an intervention can only change outcomes that actually depend on the state it altered. Unrelated rolls stay identical across timelines, so when two histories differ, the difference is a genuine consequence. The tests check this (`EventsBeforeAnInterventionAreIdenticalAcrossTimelines`).

## The causal ledger

Each `SimEvent` lists the earlier events whose resulting state was read when it was produced. That state is carried explicitly: a pebble's `causeEventId`, a villager's `marks["spark:engineering"]`, a relationship's `causeEventId`, a fire's origin, the active `ScarcityEventId`, and so on. `roots` (the upstream player interventions) and `depth` are derived when the event is recorded. The ledger answers ancestry, descendants and the primary chain queries. Minor happenings are recorded only when they belong to a chain, which keeps the ledger meaningful.

**No fake claims:** a chain exists only if code actually propagated a cause. In addition, *Historical Insight* re-simulates the world without the root intervention and reports whether the event would still have happened.

## Timelines, save/load, replay and branching

A world is exactly `(seed, scenario, starting rules, ordered inputs)`.

- **Save:** writes the whole world as a snapshot (`World.Snapshot.cs`, about 90 KB for a village two weeks old, a few milliseconds) next to the inputs. Continue reads the snapshot, however old the village is. A save from before snapshots, or with an older snapshot format, is lived again from its inputs, a slice a frame behind a progress bar, and saved whole the next time.
- **Places:** `WorldShelf` keeps three villages and one place for each challenge and bonus world, each a `SaveStore` folder of its own, so that starting one never writes over another. A fourth village asks which one makes room.
- **What belongs to one world is kept with it:** the day that is going on there (`DaySheet`: points and longest run up to the next morning paper, one for each timeline), a glimpse that has been earned and not used yet, and extra timelines. `Profile` only holds what belongs to the player wherever they are.
- **When:** every 20 seconds if anything changed and nothing exciting is going on, and at once at the morning paper, in the pause menu and when the page or the app is left. A browser tells the game nothing about that, so the web page calls `Leaving` itself. While the page is hidden the village waits in silence (`GameSession.Away`).
- **The web page and the game** (`Assets/WebGLTemplates`, `GOAPage.jslib`, `PageBridge`): the game calls `goaOverlay(open)` when something covers its title. The first of these calls also says that the game is there. From then on the page tells it about notches (`SafeArea`), leaving (`Leaving`) and being hidden (`PutAway`, `TakenUp`), and as soon as the game has drawn its first picture, the loading page makes way.
- **Graphics programs before the game** (`tools/web/finish.mjs`, `Build/Web.programs.json`): a browser that has never seen the game would build its materials one after another during the first picture, for 5 to 10 seconds. The list holds them for the two settings a browser starts with (phones Low, computers Medium). The page makes them ready in a worker while the game is loading, and the browser has them at hand when the game asks. It only takes a program for the same if the same WebGL extensions are switched on, so the list names those too. It belongs to one build: run the tool after every web build. Without the list, or outside Chromium, the start is as it was.
- **Stamped addresses:** the files of a build always have the same names, and `web/vercel.json` lets a browser keep them for an hour. The same tool puts `?v=` and a fingerprint of their contents behind the addresses in `index.html`, so that nobody who comes back right after a release gets old and new files mixed.
- **Sounds** (`Synth`, `AudioDirector`): every sound is computed when the game starts, in the order somebody needs it. Where there is a second thread it all happens there. A browser has only one, so there a few milliseconds of every picture go into it; the long sounds come in portions for that.
- **What the start costs** (`Bootstrap.Mark`, dev command `startup`): the milliseconds of each step up to the first pictures.
- **Moving between worlds:** every way in (new, continue, another timeline, a second chance, the title) goes through `GameSession.ForgetWorld`, which drops what belonged to the world before.
- **Rules versions:** a world remembers which rules it lives by. New rules only apply to new worlds; an old one gets them through a recorded `Upgrade` input, so its past never changes. Version 2 added the pranks. The challenges keep the odds they were designed with.
- **Replay:** rebuilds the world just before an event and plays it back, applying later inputs at their recorded times.
- **Branch:** keeps the inputs before time T and diverges from there.
- **Glimpse of the future:** clones the world, applies a hypothetical input, runs two years with and without it, and lists the events that differ.
- **Compare:** diffs event signatures between any two worlds at the same moment.

## Mischief

The part that makes it a game. Three layers, each of which only knows the one below it:

- **The simulation** (`World.Pranks.cs`): toys that give way when nudged, runners that follow a path and bowl over whoever is in the way (barrels, goats, pigs, sheep), happenings that cover a patch for a while (frogs, coins, bees, a dance, a fallen star), dominoes, onlookers who laugh. Everything goes through one function, `Tumble`. `InReach` predicts how many people a push would catch at the moment it would happen: that is the gold number over each toy in Rush. Each event carries a `look`: what it should look like, never how to draw it.
- **The score** (`Game/Fun`): `ScoreKeeper` listens to events that go back to the player, multiplies them while a run lasts and fills the miracle bar. `Profile` holds what outlives a world (points, rank, records). `Today` has the daily gift, tasks and chest, `WishBook` the villagers' wishes, `Gazette` writes the morning paper from the ledger alone. None of it can change what happens in the village.
- **The show:** `ActionCam` follows what the last act set in motion, `Photographer` takes the picture for the paper, `UIRoot.Play.cs` has the comic words, the run meter and, in Rush, the badges.

`Opening` finds a splendid first prank: the simulation is exact, so a push can be tried on a copy first. For a player's very first game it starts in one of twenty villages picked that way, at the right minute. Changing how people live means picking them again (`SimBench -goaScan 900`); a test notices. For the first miracle time flies until the village has gathered at the fair (`Lesson.Miracle`; the same test counts them). The introduction counts as done when its last card appears, and steps aside when somebody would rather play. It only begins again while there is nothing to lose (`Opening.WorthBeginningAgain`).

## The player's own hand

In a village of one's own nothing is worked by tapping it. Whatever is loose is taken hold of and does what such a thing would do; what is fixed is pulled, swung open or shoved; the powers and the miracles stay under the finger for as long as it is down.

- **Two halves.** How a pebble rolls, a melon flies and a stone skips over the river is worked out in front of the player and in the player's time: `Roller` moves one body at a time against the ground, the walls, roofs and trees the village is drawn with. The village itself only hears what comes of it, as recorded inputs (`PlayerInput.Hand`, `World.Hand.cs`): taken, ran into somebody, knocked something over, came to rest. So a replay, a branch and a what-if are still exact, and nobody has to store a path.
- **One push is one act,** however many people it bowls over. The act is written down when it first has a consequence, and everything that comes of it goes back to it. It costs no energy and earns none.
- **The hand** (`Game/Control/Hand*.cs`): `Hand` has the finger and the camera, `Hand.Loose` what rolls and flies, `Hand.Led` what runs after the finger (bees, goats), `Hand.Light` the light that somebody follows, `Hand.Called` the miracles. `PowerController` only decides who gets the finger: the hand, a power, or the camera. Two fingers always mean the camera.
- **What can be held** is a list of kinds (`Make` in `Roller.cs`: weight, bounce, how high it is carried, whether it breaks) and one function in the rules (`World.CanLift`). `World.Pieces` says how many there are to take: six barrels, seventeen melons, four sheets.
- **In its place, half taken, or lying about.** What something else has brought down can be picked up as well (`World.LiesAbout`), and what is left of a stack topples when something rolls into it (`Hand.Topple`). Loose things knock each other away like marbles, the heavy ones further (`Roller.Clash`), and a tremor makes all of them hop (`Hand.Jolt`).
- **What the finger is on in the picture is what it means** (`Hand.Point`, `Hand.Meant`). The ground under a finger lies behind whatever stands there, a metre for every metre of its height. So first come the people and the stacks whose picture is under the finger, then the houses (`WorldView.MeetsHouse`): what is held goes up the wall and over the roof with the finger, and is never out of sight. A finger is quicker than what it holds: when it is past a house already, the pebble climbs over after it (`Roller.Walls`), goats look for a way round (`Hand.Led`), and only the cart stays on the ground. How high a roof, a porch or an awning is, is read from the very shape that is drawn (`WorldView.Top`).
- **A throw is helped a little.** Somebody who stands about where it is going gets it (`Aim`), and a slow roll bends towards people (`Bend`). Without that nobody hits anything with a thumb. The very first push of all is helped a lot (`GameSession.FirstPush`).
- **Miracles are led** (`World.Called.cs`, `HandStep.Steer`): twice a second the village is told where the finger is. The rain falls there, everybody runs after the silver, the dancers go in a line behind it and the herd gallops after it. A miracle that is only called down, as in Rush and in older histories, stays where it began.
- **Whoever holds something is playing, not reading.** As long as something is in the hand or in the air, time goes by at a speed at which one can follow it, no card comes up, the open one goes away, and rings and numbers keep quiet (`Hand.Busy`, `UIRoot.Calm`).
- **Near the edge of the picture the village moves along under the finger** (`Hand.Watch`), so a pebble can be pushed from one end of the valley to the other.
- **In a challenge** one push may be all there is, and its odds were set for a nudge. The pebble goes along with the finger there, too, but only as far as a nudge goes, and nothing has happened before it is let go; back where it was, it never will have (`Hand.Shove`, `PowerController.PreviewShove`). Nothing rolls or flies on by itself there. Rush still has its gold numbers, and is not open until it is played by hand, too (`Rush.Open`).

## Rush

One round of pranks against the clock, in a village that is the same for everybody on one date. It is all there, but its buttons on the title and in the morning paper are put away for now (`Rush.Open`): a round is still played by tapping gold numbers.

- **The village** (`Rush.Picked`): 36 of them take turns, one a day on the player's own calendar, so that two days in a row differ in season and miracle. Each is a world like any other, with a scenario of its own (`ScenarioDef.Rush`): the seed also decides the day of the year, it is always dry, energy comes back every three seconds of play, and a toy is ready again as soon as its prank is over (`toyRest`, `World.ShortestRest`): after 15 seconds of play for most of them, 28 for the melons, 42 for the goats, who have to come home first. Everybody has the miracle of the day, whatever their rank has opened. Changing how people live means picking them again: `SimBench -goaRush 168` measures villages at several hours, `-goaRush -1` the picked ones, and a test notices.
- **The round** (`RushRound`): the clock counts the village's time, not the player's, so a pause, an ad or a slow phone never costs a second. The village stands still until the first prank; that starts the clock. A run buys a second when it reaches 5 mishaps and another at 12. When the time is up nothing more can be set off, but what is under way may still arrive, for 4.5 seconds at most. The 30 seconds more (`GameSession.MoreTime`) are a grant of energy like any other, except that in a round it also makes every toy ready again. Behind the page the village then lives on for a few minutes, until people are near the toys again (`Rush.Gather`); that counts for nothing, and the clock waits for the next prank as at the beginning.
- **The score** is the village's own `ScoreKeeper`, writing on a sheet of the round instead of the player's profile (`ScoreKeeper.Use`). Only the miracle bar fills more slowly, because more goes wrong at once. When the round is over, `Rush.Book` writes down the bests and hands a twentieth of the points to the player's rank, at most 6,000 a day. A good day in the village brings several times that. (A new rank fills the village's miracle bar, as it always does.)
- **The player's village is left alone.** A round begins like every other way into another world (`GameSession.ForgetWorld`), and nothing of it is ever saved (`WorldShelf.Keeps`): it is over within two minutes or not at all.
- **`Pretender`** plays rounds by itself, quickly or slowly, carefully or not. SimBench sets the stars with it, the tests play whole rounds, and `pretend 3 0.75` lets it play in the real game.

## Interface

UI Toolkit, built in code (`UIRoot`, one file for each part) and styled in `Resources/UI/GOA.uss`. There are three layouts (upright phone, sideways phone, desktop), switched by classes on the root.

- **One pop-up at a time** (`UIRoot.Moments.cs`): cards queue with a weight and a best-before time, and new ranks that come together are one card.
- **Long jobs** (loading, skipping years, comparing worlds) run in steps behind a page with a bar and a Stop button. The camera draws nothing meanwhile (`CameraRig.Blind`).
- **The web of history** (`TimelineGraph`) shows bands for how much went on, and dots only for the player's acts, turning points and what came of them; everything else gets a dot where there is room, so zooming in shows more.
- **The codex** is an album of medals; `Codex` knows which picture and hint belong to each.

## Rendering

Nearly all art is generated in code:

- `MeshKit`: faceted low-poly primitives with vertex colours; vertex alpha carries the wind-sway weight
- `TerrainBuilder`: a pure height function plus broad surface colours. What is finer than the mesh (the edges of lanes, the paving round the well, the furrows) is drawn per pixel by the ground shader
- `VillageMap`: one 512-pixel picture of the village from above: where lamplight falls, how dark it is at the foot of a wall, how near a lane is. The ground, houses, people and animals all look things up in it, so two dozen street lamps cost one texture read
- `Foliage`: GPU instancing in 48 m cells with frustum and distance culling
- `Grass`: one patch of tufts drawn again and again around the camera; the shader takes the colour from the ground they stand on, bends them with the wind and keeps them off lanes and floors
- `BuildingFactory`: 15 building types and five house tiers
- `CitizenView`, `People`: villagers with real proportions (CC0 bodies and movements, prepared by `tools/people`), posed in the vertex shader from baked frames and drawn many at a time
- `Herd`, `Pigeons`, `Toys`: animals and loose things from soft tubes; every corner knows which limb it belongs to

Custom URP shaders live in `Resources/Shaders`:

- `GOA/Stylized`: wrapped lighting, shadows, point lights, rim light, wind, season tint, snow, and the ground's lanes, paving and furrows
- `GOA/Villager`, `GOA/Beast`: people and animals in the same light
- `GOA/Water`: depth colour, foam and glints
- `GOA/Sky`: gradient, sun, moon and stars
- `GOA/Particle`: texture-free particles
- `GOA/Glow`: causal threads and ripples

Post-processing is ACES, bloom, grading, vignette, and a tilt-shift-style depth of field on High quality. The renderer is set to Forward for mobile friendliness.

## Performance notes

- The simulation is event-driven. A simulated year takes one to two seconds headless on the development laptop; `SimBench` measures it and prints a fingerprint of each world to compare before and after a change.
- Foliage is instanced and culled per cell. A phone starts on Low, which has no standing grass (`Grass`): there the meadow is only painted.
- The painted meadow costs two texture reads. `tools/art/grass_blades.py` draws the blades into the blue channel of `GroundDetail.png`; the ground shader lays them in two sizes, and lanes, paving, fields and thin snow end between them.
- Quality presets change shadow distance and cascades, MSAA, render scale and DOF.
- Windows player, Ryzen 3 3250U with integrated graphics at 1280×720: about 79 fps average, 66 fps for the worst 1% (`-goaBenchmark`; see DEVLOG). In the Editor, about 35–45 fps with Game view overhead.

## Playing it without a window

A finished web build is played without a window by `tools/web/phone.mjs`: an invisible browser at phone or computer size that taps, drags (real touches), takes pictures and measures at full speed, on a first visit every time.

`GOA.EditorTools.PlayRemote.Run` starts the real game in an editor without a window and lets a text file hold the controls (`Game/Core/Remote.cs`):

```
Unity -batchmode -projectPath . -executeMethod GOA.EditorTools.PlayRemote.Run -goaRemote Logs/remote
```

Every line added to `Logs/remote/commands.txt` is one command; answers go to `answers.txt`, pictures next to it, and saves into the same folder, never to a player's own.

- On the screen: `size 412 915 1.25` (any phone size), `shot name`, `bare name` (without the interface), `film name 6 0.4`, `tap x y`, `press Play` (both stay down for a tenth of a second, like a finger, and the game goes on meanwhile), `list`, `lint` (finds words that are cut off or lie on each other), `back`, `away` and `again`, `wait 2`, `quit`.
- With a finger: `drag 1.2 257 900 300 700` (seconds, then places in pixels of the picture), `pull 1.5 -8 -2.6 4 0` (the same along the ground, in metres). `seen` lists everybody and everything in the picture that can be held, and where. The finger goes on while the next commands run: first the drag, then the `film`. On a page it is `swipe 0.4 600 300 600 150`, for what can be scrolled.
- In the village: `start sandbox 159`, `skip 24`, `speed 0`, `cam x z distance yaw pitch`, `weather Snow`, `toy Barrels`, `miracle FrogRain x z`, `newday`, `quality 0`; see `DevTools.Run`.
- A round against the clock: `rush` (today's), `rush 5` (one of the picked villages), `round` (how it stands), `pretend 3 0.75` (somebody plays it), and `where .badge` or `where Again` for the places a script has to tap.
- The same commands work in the browser with `?dev=1`: `unityInstance.SendMessage("GOA", "Dev", "skip 24")`.
- `reimport <file>` takes in a changed style sheet, shader or ground texture while the game runs. Started with `-goaNewer <folder>`, `renew` takes everything that is newer in that folder, code as well, compiles it and starts the game again: under two minutes, without starting the editor again.
