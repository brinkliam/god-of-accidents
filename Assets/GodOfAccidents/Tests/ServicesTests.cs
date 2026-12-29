using System.Linq;
using GOA.Services;
using NUnit.Framework;

namespace GOA.Tests
{
    class FakeGate : IGameplayGate
    {
        public bool IsCriticalMoment { get; set; }
        public bool IsOnline { get; set; } = true;
    }

    public class AdManagerTests
    {
        ManualClock _clock;
        MockAdProvider _ads;
        EntitlementStore _ent;
        AnalyticsService _an;
        FakeGate _gate;
        AdManager _mgr;

        [SetUp]
        public void Setup()
        {
            _clock = new ManualClock { Now = 1000 };
            _ads = new MockAdProvider();
            _an = new AnalyticsService(_clock, true, "test");
            _ent = new EntitlementStore(true, _an);
            _gate = new FakeGate();
            _mgr = new AdManager(AdConfig.Default(), _ads, _clock, _ent, _an, _gate);
            _mgr.Initialize();
        }

        [Test]
        public void RewardGrantedExactlyOnceEvenWithDuplicateCallbacks()
        {
            _ads.DuplicateCallbacks = true;
            int grants = 0;
            _mgr.ShowRewarded(Placements.ExtraEnergy, g => grants++);
            Assert.AreEqual(1, grants);
            Assert.AreEqual(1, _an.Count("ad_duplicate_callback"));
        }

        [Test]
        public void NoRewardWhenSkippedOrFailed()
        {
            int grants = 0;
            _ads.SkipNextShow = true;
            _mgr.ShowRewarded(Placements.ExtraEnergy, g => grants++);
            _clock.Now += 1000;
            _ads.FailNextShow = true;
            _mgr.ShowRewarded(Placements.ExtraEnergy, g => grants++);
            Assert.AreEqual(0, grants);
        }

        /// <summary>
        /// Closed early, an ad gives nothing, and so it uses nothing up: the button that is still there works, as often as somebody
        /// changes their mind, and the reward is as good as before.
        /// </summary>
        [Test]
        public void AnAdThatWasClosedEarlyUsesNothingUp()
        {
            foreach (var p in AdConfig.Default().placements.Where(p => p.format == AdFormat.Rewarded))
            {
                int grants = 0;
                for (int i = 0; i < 20; i++)
                {
                    _ads.SkipNextShow = true;
                    bool stands = false;
                    AdResult last = AdResult.Completed;
                    _mgr.ShowRewarded(p.id, _ => grants++, (r, _) => { last = r; stands = _mgr.CanShow(p.id, out string _); });
                    Assert.AreEqual(AdResult.Skipped, last, p.id);
                    Assert.IsTrue(stands, p.id + ": the page looks the very moment the ad is gone");
                }
                Assert.AreEqual(0, grants, p.id);
                _mgr.ShowRewarded(p.id, _ => grants++);
                Assert.AreEqual(1, grants, p.id + ": and now to the end");
                Assert.AreEqual(p.cooldownSeconds == 0 && p.maxPerSession != 1, _mgr.CanShow(p.id, out string _), p.id + ": the one that was seen counts");
            }
        }

        /// <summary>An ad that will not play is no reason to wait ten minutes, and it takes nobody's place. But it is not asked for again and again.</summary>
        [Test]
        public void AnAdThatWouldNotPlayRestsForAMomentAndCountsForNothing()
        {
            foreach (var p in AdConfig.Default().placements.Where(p => p.format == AdFormat.Rewarded))
            {
                int grants = 0;
                for (int i = 0; i < 20; i++)
                {
                    _ads.FailNextShow = true;
                    _mgr.ShowRewarded(p.id, _ => grants++);
                    Assert.IsFalse(_mgr.CanShow(p.id, out string _), p.id + ": a button that could only fail again");
                    _clock.Now += AdManager.AfterFailure;
                    Assert.IsTrue(_mgr.CanShow(p.id, out string why), p.id + ": " + why);
                }
                Assert.AreEqual(0, grants, p.id);
            }

            // the ones between two games: whoever has seen none has none behind them
            int shown = _ads.ShowCount;
            for (int i = 0; i < 5; i++)
            {
                _ads.FailNextShow = true;
                AdResult last = AdResult.Completed;
                Assert.IsTrue(_mgr.TryShowInterstitial(Placements.AfterChallengeResults, r => last = r), "tried again: " + i);
                Assert.AreEqual(AdResult.Failed, last, "whoever waits for it goes on");
                Assert.IsFalse(_mgr.TryShowInterstitial(Placements.AfterChallengeResults));
                _clock.Now += AdManager.AfterFailure;
            }
            Assert.AreEqual(shown + 5, _ads.ShowCount);
            Assert.IsTrue(_mgr.TryShowInterstitial(Placements.AfterChallengeResults), "the first one that anybody sees");
            _mgr.NotifyGameplay();
            _clock.Now += AdManager.AfterFailure;
            Assert.IsFalse(_mgr.TryShowInterstitial(Placements.ReturnToWorldSelect), "and from then on the distance is kept");
        }

        [Test]
        public void RewardedCooldownAndDailyCapsApply()
        {
            int grants = 0;
            _mgr.ShowRewarded(Placements.ExtraEnergy, g => grants++);
            AdResult last = AdResult.Completed;
            _mgr.ShowRewarded(Placements.ExtraEnergy, g => grants++, (r, _) => last = r);
            Assert.AreEqual(1, grants, "second request inside the cooldown must not grant");
            Assert.AreEqual(AdResult.Blocked, last);
            for (int i = 0; i < 20; i++) { _clock.Now += 200; _mgr.ShowRewarded(Placements.ExtraEnergy, g => grants++); }
            Assert.AreEqual(4, grants, "session cap of 4 for extra energy");
        }

        [Test]
        public void OfflineMeansUnavailableAndNoReward()
        {
            _gate.IsOnline = false;
            AdResult res = AdResult.Completed; int grants = 0;
            _mgr.ShowRewarded(Placements.GlimpseOfFuture, g => grants++, (r, _) => res = r);
            Assert.AreEqual(AdResult.Unavailable, res);
            Assert.AreEqual(0, grants);
        }

        [Test]
        public void NoFillIsHandledGracefully()
        {
            _ads.Fill = false;
            var fresh = new AdManager(AdConfig.Default(), _ads, _clock, _ent, _an, _gate);
            fresh.Initialize();
            AdResult res = AdResult.Completed;
            fresh.ShowRewarded(Placements.GlimpseOfFuture, g => Assert.Fail("no reward without an ad"), (r, _) => res = r);
            Assert.AreEqual(AdResult.Unavailable, res);
        }

        /// <summary>The game wakes the ads only once "Your choice" has been answered.</summary>
        [Test]
        public void NothingIsLoadedOrShownBeforeTheStart()
        {
            var ads = new MockAdProvider();
            var m = new AdManager(AdConfig.Default(), ads, _clock, _ent, _an, _gate);
            Assert.IsFalse(m.CanShow(Placements.DoubleGift, out _));
            Assert.IsFalse(m.TryShowInterstitial(Placements.ReturnToWorldSelect));
            m.ShowRewarded(Placements.DoubleGift, _ => Assert.Fail("no reward without an ad"));
            Assert.AreEqual(0, ads.ShowCount);
            Assert.IsFalse(ads.IsReady(Placements.DoubleGift, AdFormat.Rewarded));
            m.Initialize();
            m.Initialize();     // a second time does no harm
            Assert.IsTrue(m.CanShow(Placements.DoubleGift, out _));
        }

        [Test]
        public void InterstitialNeverDuringCriticalMoments()
        {
            _gate.IsCriticalMoment = true;
            Assert.IsFalse(_mgr.TryShowInterstitial(Placements.AfterChallengeResults));
            _gate.IsCriticalMoment = false;
            Assert.IsTrue(_mgr.TryShowInterstitial(Placements.AfterChallengeResults));
        }

        [Test]
        public void InterstitialNeverRightAfterLaunch()
        {
            var clock = new ManualClock { Now = 5 };
            var m = new AdManager(AdConfig.Default(), new MockAdProvider(), clock, _ent, _an, _gate);
            m.Initialize();
            Assert.IsFalse(m.TryShowInterstitial(Placements.AfterChallengeResults));
            clock.Now = 400;
            Assert.IsTrue(m.TryShowInterstitial(Placements.AfterChallengeResults));
        }

        [Test]
        public void NoConsecutiveInterstitials()
        {
            Assert.IsTrue(_mgr.TryShowInterstitial(Placements.AfterChallengeResults));
            _clock.Now += 2000;
            Assert.IsFalse(_mgr.TryShowInterstitial(Placements.ReturnToWorldSelect), "needs gameplay in between");
            _mgr.NotifyGameplay();
            Assert.IsTrue(_mgr.TryShowInterstitial(Placements.ReturnToWorldSelect));
        }

        [Test]
        public void AdFreeBlocksInterstitialsButNotRewardedAds()
        {
            var store = new TestPurchaseProvider();
            store.Purchase(Products.RemoveAds, (r, receipt) => _ent.Accept(receipt));
            Assert.IsTrue(_ent.Has(Products.RemoveAds));
            Assert.IsFalse(_mgr.TryShowInterstitial(Placements.AfterChallengeResults));
            int grants = 0;
            _mgr.ShowRewarded(Placements.HistoricalInsight, g => grants++);
            Assert.AreEqual(1, grants);
        }

        [Test]
        public void TestReceiptsAreRejectedOutsideTestMode()
        {
            var prod = new EntitlementStore(false);
            Assert.IsFalse(prod.Accept(new PurchaseReceipt { productId = Products.RemoveAds, transactionId = "TEST-1", validated = true, isTest = true }));
            Assert.IsFalse(prod.Accept(new PurchaseReceipt { productId = Products.RemoveAds, transactionId = "GPA-1", validated = false }));
            Assert.IsTrue(prod.Accept(new PurchaseReceipt { productId = Products.RemoveAds, transactionId = "GPA-1", validated = true }));
        }

        [Test]
        public void RestoreRegrantsEntitlement()
        {
            var store = new TestPurchaseProvider();
            store.Purchase(Products.RemoveAds, (r, rec) => { });
            var fresh = new EntitlementStore(true);
            store.Restore(list => { foreach (var r in list) fresh.Accept(r); });
            Assert.IsTrue(fresh.Has(Products.RemoveAds));
        }

        [Test]
        public void AnalyticsRecordsNothingWithoutConsent()
        {
            var a = new AnalyticsService(_clock, false, "s");
            var sink = new MemorySink();
            a.AddSink(sink);
            a.Track("session_start");
            a.TrackRevenue("x", 1);
            Assert.AreEqual(0, sink.Events.Count);
            Assert.AreEqual(0, a.EstimatedRevenueUsd);
            a.SetConsent(true);
            a.Track("session_start");
            Assert.AreEqual(1, sink.Events.Count);
            StringAssert.Contains("\"name\":\"session_start\"", sink.Events[0].ToJson());
        }
    }
}
