# Monetization

Status: **Phase 1 (foundation) and Phase 2 (gameplay integration with mock ads) are done.** No live ads, no real purchases, and no ad or store accounts touched.

## Design

```
gameplay / UI ──► AdManager ──► IAdProvider ──► MockAdProvider (editor, browser)
                     │                          AdMob / LevelPlay provider (device, not yet written)
                     ├─ EntitlementStore ◄── IPurchaseProvider ◄── TestPurchaseProvider | Unity IAP (device, not yet written)
                     ├─ AnalyticsService (consent-gated) ──► sinks (local JSONL file now)
                     └─ IGameplayGate (critical moment? online?)
```

Gameplay code only ever names a **placement** (`Placements.*`); it never calls an SDK.

### Rewarded placements (voluntary)

| Placement | Reward | Default limits |
|---|---|---|
| `rw_glimpse_future` | foresee 2 years of consequences before acting | 60 s cooldown, 6 per session, 15 per day |
| `rw_extra_energy` | +3 divine energy (recorded as a timeline input, so replays stay exact) | 120 s, 4 per session, 10 per day |
| `rw_second_chance` | undo your last intervention after a failed challenge | 30 s, 3 per session, 8 per day |
| `rw_historical_insight` | full cause web plus a counterfactual check | 60 s, 6 per session, 15 per day |
| `rw_bonus_world` | unlocks "The Restless Year" for the session | 600 s, 1 per session, 2 per day |
| `rw_timeline_experiment` | one extra alternate timeline slot | 120 s, 3 per session, 8 per day |
| `rw_double_gift` | today's gift or the finished tasks' chest, doubled | none, 1 per session, 1 per day |
| `rw_fill_miracle` | fills the miracle bar once | 150 s, 4 per session, 10 per day |
| `rw_double_paper` | the points in the morning paper, counted twice | 60 s, 4 per session, 10 per day |
| `rw_rush_seconds` | 30 more seconds in the round of Rush that has just ended, with full energy, every toy ready and people near them | once a round; 60 s, 5 per session, 12 per day |

A rewarded ad is offered **only** when one is available and its reward would be of use (`EnergyAd`, `GlimpseAd`): more energy buys nothing in a challenge where the acts are counted, or when the bar is full. `CanOffer` decides that, and every button for an ad is made with `UIRoot.Offer`, which asks it: the button is there exactly as long as a press would play an ad. If the answer changes while the page is open, the button leaves its place empty until the answer is yes again, so that nothing moves under a finger.

A reward is granted **only** on `Completed` with `rewardEarned`, and only once per show token. Duplicate SDK callbacks, skips, failures, no-fill and offline are all handled and covered by tests.

**An ad that gave nothing uses nothing up.** The pauses and limits in the table begin with an ad that was watched to the end. After one that was closed early the offer stands, and its button works at once. After one that would not play, the offer rests for 30 seconds (`AdManager.AfterFailure`) and counts for nothing.

**What an ad has earned stays in the world it was earned in.** A glimpse that has not been used yet and an extra timeline are saved with that world at once (`SaveFile.glimpse`, `SaveFile.branches`). They wait there, also after the game has been closed, and no other world gets them.

### Interstitials (natural breaks only)

These fire when somebody leaves a challenge results card (whichever way they go on), when they return to the main menu, and after the morning paper has been read (from the third paper on, not after one that was doubled with a rewarded ad, 300 s apart, 3 per session). Between two rounds of Rush there may be one when somebody presses "Again" (`int_rush_again`: 300 s apart, 2 per session), but not before their third round of the sitting and never after a round with a rewarded ad. A round takes about a minute and a half, so with the general limits at least two rounds lie between two of these. They are blocked during critical moments: an active fire, a rolling cart, a crow in flight, a recent player-caused chain, a cinematic, a replay, or a power gesture in progress. The results card and the menu are breaks by themselves, so nothing counts as critical there. They are also blocked in the first 180 s of a session, back-to-back without gameplay in between, beyond 3 per session, within 240 s of each other, and for anyone who owns `goa_remove_ads`. All values live in `AdConfig.Default()`. Tune them with real retention data.

### Ad-free purchase

The product is `goa_remove_ads`, non-consumable. Entitlements can only come from a *validated* receipt. Test-store receipts are rejected unless the store runs in test mode, so a development unlock cannot leak into production. Restore is supported.

### Analytics

Nothing is recorded without consent, and both switches start as "no". That is why the question can wait: it comes on the title after somebody's first game, not in front of it. If they ask for a rewarded ad before that, the question comes first and the ad right after it. **Until it has been answered the ad provider is not even started** (`AdManager.Initialize`), so nothing is loaded and no interstitial can appear. Each launch gets a random session id and no personal data is collected.

Events tracked:
- session start and end, and daily active
- world start and load, power used, challenge won/failed
- rounds of Rush, started and finished (points, stars, longest run, whether the 30 seconds were taken)
- codex unlocks, branches and replays
- ad offers, starts, completions, skips and unavailability
- interstitial impressions and skips
- estimated revenue per placement (mock eCPM)
- IAP start and result

Events are written to `goa_analytics.jsonl` in the persistent data path. An internal dashboard is under Settings ▸ Developer ▸ Analytics dashboard.

## Phase 3: going native (needs your accounts)

1. **Create accounts and apps:** Google AdMob (Android and iOS apps), Google Play Console, Apple Developer. *This is your step; I won't create accounts or change them.*
2. **Install the plugin:** Google Mobile Ads Unity plugin (official, `googleads-mobile-unity` GitHub releases), or Unity LevelPlay if you want mediation through ironSource.
3. Implement `AdMobProvider : IAdProvider`:
   - map placements to ad unit ids from a config asset that is not committed;
   - use **Google's test ad unit ids** until release;
   - grant rewards only from `OnUserEarnedReward`;
   - forward paid events into `AnalyticsService.TrackRevenue` for impression-level revenue;
   - expect `Load` to be asked for again and again while a button is on the screen: do nothing while an ad is on its way or there already, and after a failure leave more and more time before asking the network again.
4. **Consent:** use Google UMP (User Messaging Platform) for GDPR/US states, and pass the result plus `GameSettings.PersonalizedAds`. Ask it where "Your choice" is asked now (`UIRoot.ShowConsent`) and call `Ads.Initialize()` only once UMP says that ads may be requested. On iOS, request ATT before personalised ads.
5. **Audience:** the game is family-friendly but not child-directed. If you target under-13s or Google Play Families, set `tagForChildDirectedTreatment` / max ad content rating G and use certified networks only.
6. **Purchases:** implement `UnityIapProvider : IPurchaseProvider` with Unity IAP. Validate receipts (Unity's local validator at minimum; a server is better) and set `EntitlementStore(testMode: false)` in release builds.
7. **Store compliance:** privacy policy URL, the Play Data safety form, Apple privacy nutrition labels, and age ratings (IARC).

## Phase 5

Only after you provide production ad unit ids and explicitly approve: switch off test mode, build, and submit. Nothing is published or activated without your go-ahead.
