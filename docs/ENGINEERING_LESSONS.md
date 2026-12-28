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

## Unity
- This project enters play mode without reloading its code: `[InitializeOnLoadMethod]` does not run again, and static
  fields keep what they held. Anything static that holds a Unity object must notice when that object is gone.
- Anything loaded on first use loads itself wherever it is first asked for. A `Ready` that somebody has to call first will
  one day not be called.
- The camera that plays the game without a window is not held back by anything: let it sleep (`Remote.cs`), or it takes the
  whole computer.

## Building
- Read the "Web build:" line in the log. The exit notice also says 0 when the build failed.
- If Windows' app protection blocks one of Unity's own tools (error 4551), its online check failed: wait and start the
  same build again. Leave the protection on, and never rename or copy a tool to get around it.
- One Unity at a time, and only when there is room (`when_room.sh`); change no project files while it runs.
- Before a release, continue an old saved world in the browser: a fresh one never shows what old saves do.
