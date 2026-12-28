# Engineering lessons

Rules this project has already paid for. Each one came from a real bug; follow them in every change, and add new ones here.

## Simulation
- Run `SimBench` before and after every simulation change. Compare the fingerprints and the seconds. A path change once made
  a year ten times slower without failing a single test, and "Continue" stood still for minutes.
- Never live a long history in one frame. Anything that can take longer than a tenth of a second goes through a stepped
  version (`...Steps`) behind the veil with a progress bar.
- A new field in `World` or anything it holds is either written in `World.Snapshot.cs` or marked `[Cache]`.
  `EveryFieldSurvivesASave` compares every field and fails if one was forgotten.
- Never change how an existing world lives. New rules go behind `Rules >= n`, and old worlds get them through a recorded
  `Upgrade` input. Otherwise old saves can no longer be lived again.
- Someone interrupted outdoors must stay outdoors: give them an open node, never a door or a hall.
- Every place where something can go wrong for somebody goes through one function (`Tumble`), so that dominoes, laughter
  and score work the same everywhere.
- A number shown to the player is a promise. Work it out with the same reckoning the thing itself uses, for the moment it
  will happen, not by counting who stands near now. `EveryToyDoesWhatItsNumberPromises` measures it.
- A power that has been paid for does something. Measure how often: one beckon in four led nowhere, because the walk was
  reckoned with a speed nobody has and whoever was waiting had left again (`ABeckonLeadsToAMeeting`). If a push would be
  wasted, say so and don't charge for it (`SomeoneFor`).
- What the player tries again gets likelier each time. Bad luck five times in a row feels like a bug.
- Courting, marrying and dice are for grown-ups: ask `IsGrownUp`, never a number of years.
- Run new tests the day they are written. Four of twenty found something real the first time they ran.

## Saving
- Nothing a player tries may cost them the world they have been living with. Every kind of world has a place of its own
  (`WorldShelf`), and when a village has to make room, the player picks which one.
- Save at the moments that matter (the morning paper, the pause menu, leaving the page or the app) and not only by the
  clock. A browser tells a game nothing when it is closed: the page has to pass it on (`Leaving`).
- Leaving writes only what is new. An old page forgotten in another tab must not write over what has been played since.
- A hidden web page goes on living and playing music unless the page tells the game (`PutAway`, `TakenUp`).
- Phones keep an app open for days. Whatever belongs to a new day (gift, tasks) is looked for while playing, not at the start.
- Save when nobody would notice a blink: not in the middle of a run, a slow moment or a chase.
- Continue where they stopped, then look at the clock: a save from three days earlier also "works".
- Every way into another world goes through `GameSession.ForgetWorld`. The first prank of an interrupted introduction was still
  remembered in the next world and crashed it, and a speed to go back to made a new village race.
- What has been announced stays announced (`Timeline.ResultSeen`). A check that runs twice a second brought the results of
  a challenge back as often as they were closed.

## Interface
- Everything that pops up at the bottom goes into the one stack. Two pop-ups with places of their own will overlap one day.
- Upright phones are laid out on a fixed width of 440 units; check at 412 px.
- Buttons in the last row must stay clear of the close button in every orientation.
- If a text explains a goal, a test must do what the text says (`GoalTests`, `WishesCanBeGrantedByDoingWhatTheySay`).
- One pop-up at a time (`UIRoot.Moments.cs`): whatever wants attention queues with a weight and a best-before time. New ranks
  that come together are one card.
- Play the introduction to its end as a new player after every change to ranks, miracles or pop-ups.
- Try every list and chart with a world that is nine years old, not only with a new one. The web of history was a solid grey
  wall, and the comparison under it printed all its rows on top of each other. What can grow longer than its page goes into
  `Scroll()`; what can grow denser than the screen shows what matters most and hints at the rest.
- "The best two" have to be sorted, not the first two that were good enough.
- Names in the code (`FieldW`, `ElderHall`) never reach the player. Every enum or node that is shown goes through a function
  that turns it into words.
- A page about somebody must not cover them (`Rig.Above`).
- A picture belongs to the story it stands under: keep one for each, not the best one of the day for all.
- In the style sheet, `.box Label {...}` beats a single class: write `.box .name`. An inline `style.display` beats the style sheet
  altogether: switch classes. After changing it look at every control, because `lint` doesn't see the invisible ones.
- An element has no size before its first layout: its width is "not a number", and `width < 10` is false for that. Ask
  `!(width >= 10)`.
- A button of the page around the game (full screen) must be told when the game shows something in the same place.
- A window with something to read is solid. Only small pieces of the HUD may be seen through: what shines through a window
  reads like a misprint.
- A thumb is wide and never holds quite still. Nothing counts as dragging before 11 units, and the nearest dot within 26 is
  the one that was meant.
- Every camera move goes through `CameraRig.Clearest`. It wants a free line of sight and open ground: a picture that is half
  roof shows nothing. The first picture a new player sees and the one every morning begins with deserve the same care as the title.
- Whatever floats (shouts, gold numbers) looks for a free seat, and looks again after moving: getting out of one's way can
  put it in another's.
- Nothing stands in front of the first prank. Questions that can wait (consent: both answers start as "no") come after it.
- Escape and a phone's back button close whatever lies on top (`GoBack`). A new page says how it is closed in `userData`.
- An ad is only offered when there is one and what it gives would be of use at that moment (`CanOffer`, `EnergyAd`,
  `GlimpseAd`). A button that can only answer "not right now" is not shown.
- No ad of any kind before "Your choice" has been answered: the provider is not started until then.
- Try every ad spot in the running game. "Never in a critical moment" sounded right, and had quietly closed the two best
  breaks there are: after a victory and on the way to the menu.
- The X of a page does what its gentlest button does. On the results card it only closed the page, and the village behind it
  stood still for ever.
- Words about people depend on their age: a child is "Dreamy", not "Romantic".
- `Show(e, on)` writes `style.display`. Nothing that is switched that way may also be hidden by a rule in the style sheet: the
  rule never wins.
- What only makes sense in some worlds (gifts, news about toys) asks the world first (`World.Mischief`), and so does every
  hint that leads there: the red dot on the rank offered a gift in the middle of a challenge, where half of it was wasted.
- The web page is there seconds before the game can hear it: `SendMessage` to something that does not exist yet is lost
  without a word. The size of the notch went that way on every visit. The page tells the game when the game first calls
  `goaOverlay`. A test command sent too early does harm: web builds have no null checks, so it reads garbage.
- When one page fades over another, words lie on words for a moment. The lower one goes at once (`UnderVeil`), and the upper
  one loses its words before it fades. The same goes for the web page's own loading screen.
- A page about something that happened tells both halves: how it came to pass, and what came of it.

## Graphics
- Palette and vertex colours are used as they are, as linear light. A hex colour from a picture comes out far too bright:
  choose the number by looking.
- Two surfaces at the same height flicker. Leave a gap, or make it one surface with a hole (`MeshKit.Hollow`).
- A sun on the horizon lights the walls and leaves the ground black. The light that is used never goes below a lowest angle.
- A small ring scaled up becomes a broad band. Keep one mesh for each size.
- What is only for the player (rings, targets) is on the layer `Fx.Signs`, so that other cameras can leave it out.
- Nothing behind a page that fills the screen needs drawing (`Rig.Blind`): a long job gets the whole computer to itself.
- A new world starts with its own weather and season. Whatever fades slowly must jump there first.
- Look at everything new with the settings a phone starts with, too. The new meadow was finished
  for a week before anybody noticed that phones did not draw it.

## Unity
- This project enters play mode without reloading its code: `[InitializeOnLoadMethod]` does not run again, and static
  fields keep what they held. Anything static that holds a Unity object must notice when that object is gone.
- Anything loaded on first use loads itself wherever it is first asked for. A `Ready` that somebody has to call first will
  one day not be called.
- The camera that plays the game without a window is not held back by anything: let it sleep (`Remote.cs`), or it takes the
  whole computer.

## Measuring
- In the desktop app's browser pane `requestAnimationFrame` ticks at half speed or slower while the game runs at full speed.
  Time the game's own loop: wrap `setTimeout` and look for `MainLoop_runner`.

## Building
- Read the "Web build:" line in the log. The exit notice also says 0 when the build failed.
- If Windows' app protection blocks one of Unity's own tools (error 4551), its online check failed: wait and start the
  same build again. Leave the protection on, and never rename or copy a tool to get around it.
- One Unity at a time, and only when there is room (`when_room.sh`); change no project files while it runs.
- Before a release, continue an old saved world in the browser: a fresh one never shows what old saves do.
