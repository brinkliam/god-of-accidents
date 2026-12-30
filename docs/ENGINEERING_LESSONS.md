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
- Somebody who has been knocked over gets up right beside what did it. Whatever lies about and trips people has to know whom
  it has had already (`HasFound`, `Happening.hit`), or one small pebble keeps the same person busy until the evening, and the
  score climbs by itself. Tests that ask whether somebody falls never notice. Ask how often the same person falls, too, and
  whether everybody gets up again.
- A number shown to the player is a promise. Work it out with the same reckoning the thing itself uses, for the moment it
  will happen, not by counting who stands near now. `EveryToyDoesWhatItsNumberPromises` measures it.
- A power that has been paid for does something. Measure how often: one beckon in four led nowhere, because the walk was
  reckoned with a speed nobody has and whoever was waiting had left again (`ABeckonLeadsToAMeeting`). If a push would be
  wasted, say so and don't charge for it (`SomeoneFor`).
- What the player tries again gets likelier each time. Bad luck five times in a row feels like a bug.
- Courting, marrying and dice are for grown-ups: ask `IsGrownUp`, never a number of years.
- Run new tests the day they are written. Four of twenty found something real the first time they ran.
- What a mode promises has to hold against every small everyday event as well, not only where the rule was set. "Rush is
  always dry" was true at six in the morning, and then a sudden shower fell into twelve of its thirty-six rounds. Look at
  the world the player will see, at the moment they see it.
- A new way to score is measured with players of different skill before it gets its limits (`Pretender`, `SimBench -goaRush`).
  The first guess for Rush gave six or seven miracles a round, and the points only told quick from slow.
- Count the seconds in which a player has nothing to do, not only their points (`Pretender.Idle`). In the first rounds of
  Rush somebody quick spent a fifth to a third of the time waiting for the next gold number, and no score showed it.
- Then count them once more on the real screen, at every size. The pretend player sees every toy, a hand on a phone only the
  ones in view: upright it still waited for a fifth of the round, because the edge of the screen kept quiet about toys with
  a single person near them.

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
- What a rewarded ad gives has to be worth having at that very moment. "+30 seconds" first began right after the last push of
  the round, with every toy resting, so there was next to nothing to do with them. With every toy ready there was still
  nobody near them, because the last push had knocked everybody down. Play the reward, not only the button.
- Something new at an edge of the screen has to be told to everything else that uses that edge. The card of a round said "tap
  a gold number" and lay over the best one: numbers inside the picture kept clear of cards, those at its edge did not.
  At the lower edge it was the short messages, in all three layouts.
- A game beside the main one writes on a sheet of its own (`ScoreKeeper.Use`) and hands over the sum once, at the end. Then
  nothing has to be put back when somebody leaves in the middle.
- What belongs to one world lives in that world and is saved with it (`Timeline.Day`, `SaveFile.glimpse`), not with the player
  and not with the session. The points of the day were kept with the player and the glimpse with the session: a look into a
  challenge began the village's day again with nothing, and the challenge got the glimpse. Ask of every new field whose it is.
  Then go into another world with it, come back, close the game, and look again.
- Every way into another world goes through `GameSession.ForgetWorld`. The first prank of an interrupted introduction was still
  remembered in the next world and crashed it, and a speed to go back to made a new village race.
- What has been announced stays announced (`Timeline.ResultSeen`). A check that runs twice a second brought the results of
  a challenge back as often as they were closed.

## Playing
- The player's own hand does the work. Every time something new had to be easy, it became one more thing to tap, and in the
  end the village played itself while somebody tapped numbers. Before anything gets a button or a number over it, ask what
  a finger would do with it: push, pull, throw, lead, draw. "Tap it and watch" is the last choice, not the first.
- Count what the player does, not only what happens. More people, more events and more points made it look livelier and
  left less to do.
- One complaint stands for its whole class. The one behind this chapter named a pebble, and it was not about the pebble:
  list everything that is worked the same way, and change all of it.
- Whoever holds something is playing, not reading. Cards, rings, numbers and swoops of the camera wait until the hand is
  empty (`Hand.Busy`), and an open card goes away as soon as something is taken.
- What follows a finger answers at once and keeps up. What the village makes of it may come a little later.
- Try everything that can be held in every state it can be in: in its place, half taken, brought down by something else, and
  with another thing thrown at it. Whatever ignores the finger in one of them feels broken in all of them.
- Everything that can be held is told apart by looking and by trying, not by a ring round it. Now and then something the
  player has never held catches the light, and that is all (`Hand.Glint`).
- A thumb hides what it holds and never aims well: hold things a little above it, show where they would come down, and help
  the throw.
- A gesture has to work again and again without waiting. Whatever makes sense only once in ten minutes is a button.
- What the finger is on in the picture is what it means. The ground under it lies behind whatever stands there: a push at
  somebody's picture went past them, and a lantern held before a porch jumped onto the roof. Follow the look from the
  camera, and ask people and houses first.
- What is held never leaves the finger: not beside a house, not over one, not at the edge of the picture.
- A finger is quicker than what it holds. Try every way in one swipe, too, and not only slowly: a pebble was still at the
  wall when the finger had long passed the house, and stayed there. The same goes for whatever follows a finger on foot, and
  for places where nothing is drawn but something is in the way: between two market stalls, or on a building site.
- Near the edge the village moves along, but only once the finger goes that way. Somebody who takes hold of something that
  happens to lie at the edge mostly wants to come away from there, and the first pebble of all lies at the edge.
- A finger that has been lifted points at nothing. Marks under a pointer (a ring, a highlight) are for the mouse only.
- Play the first minutes with a clumsy finger, too: miss, let go halfway, take the wrong thing, only tap, do nothing. A step
  that waits for one thing to happen gets stuck on everything else that can happen instead.
- A camera that goes to where it matters asks first whether the player can see that place already. If they can, it stays.
- One page at a time. A second one right behind the first is closed without being read.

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
- The same goes for a player who has been here for months. The badge at the top had been measured with the first ranks, and the title
  of the last one was cut off on every phone. What shows words that change gets a `min-width` and a `max-width`, not a `width`, and is
  looked at with the longest of them.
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
- Every camera move goes through `CameraRig.Clearest`. It wants a free line of sight (past houses and trees) and open ground: a picture that is half
  roof shows nothing. The first picture a new player sees and the one every morning begins with deserve the same care as the title.
- Whatever floats (shouts, gold numbers) looks for a free seat, and looks again after moving: getting out of one's way can
  put it in another's.
- Nothing stands in front of the first prank. Questions that can wait (consent: both answers start as "no") come after it.
- Escape and a phone's back button close whatever lies on top (`GoBack`). A new page says how it is closed in `userData`.
- An ad is only offered when there is one and what it gives would be of use at that moment (`CanOffer`, `EnergyAd`,
  `GlimpseAd`). A button that can only answer "not right now" is not shown: every one is made with `Offer`, and looks again as
  long as its page is open.
- What was called off or went wrong uses nothing up: no pause, no limit, no bar. An ad that was closed early started the same
  minute of waiting as one that had been watched, and its button stood there all that time without doing anything.
- What the game answers to a button is said where the button is. Short messages lay behind an open page, so that whoever closed
  an ad early there never read why nothing came of it. They stand in front of it now (`TickToasts`).
- What only looks ahead changes nothing. With a glimpse waiting, the wind swept the village while the player was still
  being asked whether they wanted it: whoever answers "nothing has happened" says so in the way everybody checks (`eventId = -1`).
- Larger text is a layout of its own: look at every page with it, too, at all three sizes. One rule with one size for every
  text had made most headings smaller than without it. Every size in the style sheet names its larger one,
  `var(--t15, 15px)` (`LargerTextMakesEveryTextLarger`).
- In a row the long words give way and are broken, and what must stay in one piece says so (`whole`: a time, a number). Without
  that, the end of the row is pushed out of the page. The layout check (`lint`) reports what a page cuts off at its side.
- A list that opens lies on nothing else that is there to be read or pressed, on the lowest screen as well. Where there is no
  height for its rows, they go into two columns.
- A button that opens and closes something asks whether it can be seen, not whether it exists. The card of a wish was there, behind
  the open drawer, and the press that was meant to show it closed it. What was asked for last is seen: what would hide it goes
  first (`MakeRoom`), or stands beside it where there is room for both.
- And it asks when the finger comes down, not when it comes up. A press has a length, and its own beginning can change the screen:
  it closed the list of miracles, the card behind the list came into the picture, and a tenth of a second later the same press took
  that card for something that had been there all along, and put it away. What a press on a button closes goes when the finger
  comes up.
- What the player has opened has its place to itself for as long as it is open, not only when it opens: a card that was there goes,
  and none comes up (`Opened`, one rule for everything that can be open). The drawer on an upright phone had been left out, because
  the cards at the bottom do not reach it. Those at the top do. Behind a page such a card ran out of time without being read.
- Look at pairs, too: open each of the things that can stay open while each of the others is, in both orders. Going through the
  pages one at a time, at every size, had found none of that.
- Test with a finger that takes its time. The `tap` of the remote control was a click without a length, and with it all of those
  pairs looked right in the editor. The first real touches in the finished build failed in four of six tries. It holds for a tenth
  of a second now, and the game goes on in the meantime.
- What gets the room that is left over needs an answer for "none". The chronicle stood there as a heading without entries, or as a
  stub of a few pixels. It hides now until one entry fits, and is measured again for every new entry: in a full list one goes as
  one comes, so that the size of the list never tells.
- In a column with a limited height, say of every part whether it gives way. If only one of them may, it is squeezed to nothing,
  and what is in it is drawn all the same, under its neighbour: the tabs of the drawer disappeared like that below a long list
  of goals. The layout check had passed over them, because it took what has no size for something that is not there.
- What wraps pushes what stands below it. A row of buttons that had always fitted into one line got a second one with larger text
  and lay on the web of history, whose top was a fixed number.
- No ad of any kind before "Your choice" has been answered: the provider is not started until then.
- Try every ad spot in the running game. "Never in a critical moment" sounded right, and had quietly closed the two best
  breaks there are: after a victory and on the way to the menu.
- A moment that is staged (the first prank, the first miracle) is looked at in every village it can happen in, at the minute it
  happens. In the one village on the screen the frogs fell on a crowd; in about half of the twenty they fell on a few
  people out in the woods or the fields.
- What only explains is done when it is shown, not when its button is pressed: people play on past the last card. And whatever
  begins something again first asks what would be lost by it, not how far a flag says somebody got.
- A page that opens closes what it would lie on (`StartLesson` and the page about a villager).
- The X of a page does what its gentlest button does. On the results card it only closed the page, and the village behind it
  stood still for ever.
- Words about people depend on their age: a child is "Dreamy", not "Romantic".
- `Show(e, on)` writes `style.display`. Nothing that is switched that way may also be hidden by a rule in the style sheet: the
  rule never wins.
- What only makes sense in some worlds (gifts, news about toys) asks the world first (`World.Mischief`), and so does every
  hint that leads there: the red dot on the rank offered a gift in the middle of a challenge, where half of it was wasted.
- The web page is there seconds before the game can hear it: `SendMessage` to something that does not exist yet is lost
  without a word. The size of the notch went that way on every visit. The first call of `goaOverlay` says that the game is
  there: only then does the page tell it anything, and only then does the loading page make way. (Web
  builds have no null checks. What comes too early reads garbage instead of failing.)
- Count what a visitor waits for. Four seconds of it were a logo behind the loading page, which has been optional since Unity 6.
- Time a first visit with an empty browser profile (`tools/web/phone.mjs`). A browser that has been there before has kept the
  graphics programs and hides 5 to 10 seconds, and every new player is a first visit.
- Every question to the graphics chip can stop whoever asks. Long preparations go into a worker, and "is it done?" comes
  before "what came of it?".
- A page on which a finger stays down for seconds says so: `user-select: none`, `-webkit-touch-callout: none` and
  `touch-action: none` on the whole page, or a phone brings up its magnifying glass, a menu or its own scrolling in the middle
  of a throw. Fields to type in keep `user-select: text`, because Safari lets nobody type there otherwise.
- Files that keep their names from one release to the next need a stamp in their address, or a returning visitor gets old and
  new ones mixed for as long as the browser keeps them.
- "Shown" is not "smooth". Look at the long tasks of the first half minute too: the music was computed one tune at a time and
  froze the picture four times for a third of a second, just when a new player starts the first prank. Once the game can be
  seen, nothing runs longer than a few milliseconds in one go. Hiding such freezes behind a longer loading page only moves them.
- A rewrite that must not change anything is compared with what it replaces, number by number (every sound, sample by sample;
  the ground at 320,000 places). Close is not the same.
- Noise that is multiplied by nothing still costs. Ask first whether a part can count at this place (`TerrainBuilder.Height`).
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
- At the end of its half turn a sine is a hair below zero, and a power or a root of that is no number at all. Hold it above
  zero first. Whatever has no place is left out and named in the log (`Crowd.Nowhere`): one landing pigeon used to hide the
  whole flock for a picture.
- Look at everything new with the settings a phone starts with, too. The new meadow was finished
  for a week before anybody noticed that phones did not draw it.
- What multiplies while somebody plays (icons over heads, people, shadows under them) must not need a bigger graphics program
  each time. In a computer's browser Unity makes a new one for every 32 more of a kind, and the picture stood still for half a
  second just when a whole crowd fell over; phones have one size for all. Count the programs after playing, not only after
  loading: the page can get ready only what its list knows (`sizes` in `tools/web/finish.mjs`).

## Unity
- This project enters play mode without reloading its code: `[InitializeOnLoadMethod]` does not run again, and static
  fields keep what they held. Anything static that holds a Unity object must notice when that object is gone.
- Anything loaded on first use loads itself wherever it is first asked for. A `Ready` that somebody has to call first will
  one day not be called.
- What runs in every picture never asks an object for its `name` and never turns an enum into text: both make a new string
  each time, and a phone pays for it with stutter. Checks hand over the object itself and ask only when there is something to say.
- The camera that plays the game without a window is not held back by anything: let it sleep (`Remote.cs`), or it takes the
  whole computer.

## Measuring
- In the desktop app's browser pane `requestAnimationFrame` ticks at half speed or slower while the game runs at full speed.
  Time the game's own loop: wrap `setTimeout` and `requestAnimationFrame` and count only the calls that draw something. The
  game moves from the second to the first about 15 seconds after it has started. When the app's window does not show the
  pane at all, everything slows down to a picture a second: such numbers say nothing.

## Building
- Read the "Web build:" line in the log. The exit notice also says 0 when the build failed.
- Go through the messages in the logs of the played games before a release, not only the errors. A warning nobody can explain
  is a fault nobody has found yet.
- If Windows' app protection blocks one of Unity's own tools (error 4551), its online check failed: wait and start the
  same build again. Leave the protection on, and never rename or copy a tool to get around it.
- One Unity at a time, and only when there is room; change no project files while it runs. Another project's editor counts,
  too: two of them once used up all the memory there was. Tell them apart by their `-projectPath`, not by their version.
- Before a release, continue an old saved world in the browser: a fresh one never shows what old saves do.
