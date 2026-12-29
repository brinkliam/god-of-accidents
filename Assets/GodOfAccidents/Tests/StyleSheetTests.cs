using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace GOA.Tests
{
    /// <summary>What can be told from the style sheet alone, before anybody looks at a page.</summary>
    public class StyleSheetTests
    {
        /// <summary>Every rule of the sheet: what it is for, and the text size it sets, as it is written.</summary>
        static List<(string selector, string size)> Sizes()
        {
            string css = File.ReadAllText(Path.Combine(UnityEngine.Application.dataPath, "GodOfAccidents/Resources/UI/GOA.uss"));
            css = Regex.Replace(css, @"/\*.*?\*/", " ", RegexOptions.Singleline);
            var all = new List<(string, string)>();
            foreach (Match rule in Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}"))
                foreach (Match m in Regex.Matches(rule.Groups[2].Value, @"font-size:\s*([^;]+);"))
                    foreach (var s in rule.Groups[1].Value.Split(',')) all.Add((Regex.Replace(s.Trim(), @"\s+", " "), m.Groups[1].Value.Trim()));
            return all;
        }

        static Dictionary<int, int> Larger()
        {
            string css = File.ReadAllText(Path.Combine(UnityEngine.Application.dataPath, "GodOfAccidents/Resources/UI/GOA.uss"));
            var d = new Dictionary<int, int>();
            foreach (Match m in Regex.Matches(css, @"--t(\d+):\s*(\d+)px")) d.Add(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value));
            return d;
        }

        static readonly Regex Named = new Regex(@"^var\(--t(\d+), (\d+)px\)$"), Plain = new Regex(@"^(\d+)px$");
        static int Normal(string size) => Named.Match(size) is Match m && m.Success ? int.Parse(m.Groups[2].Value) : int.Parse(Plain.Match(size).Groups[1].Value);

        /// <summary>
        /// "Larger text" makes every text larger, and what was bigger than something else stays bigger. One rule with one size for
        /// all of them had made most headings smaller than they are without it.
        /// </summary>
        [Test]
        public void LargerTextMakesEveryTextLarger()
        {
            var larger = Larger();
            Assert.Greater(larger.Count, 20);
            int last = 0;
            foreach (var p in larger.OrderBy(p => p.Key))
            {
                Assert.Greater(p.Value, p.Key);
                Assert.GreaterOrEqual(p.Value, last, p.Key + "px");
                last = p.Value;
            }
            int most = larger.Keys.Max();
            Assert.GreaterOrEqual(most + 1, larger[most] - 1, "what comes after the last one stays as it is, and is not overtaken by much");

            var sizes = Sizes();
            Assert.Greater(sizes.Count, 100);
            foreach (var (selector, size) in sizes.Where(s => !s.selector.StartsWith(".large-text")))
            {
                var m = Named.Match(size);
                if (m.Success)
                {
                    Assert.AreEqual(m.Groups[1].Value, m.Groups[2].Value, selector + ": " + size);
                    Assert.IsTrue(larger.ContainsKey(int.Parse(m.Groups[1].Value)), selector + ": nothing larger is known for " + size);
                }
                else Assert.IsTrue(Plain.IsMatch(size) && Normal(size) > most, selector + " has a size of its own and would not grow: write var(--tN, Npx) instead of " + size);
            }
        }

        /// <summary>Where there is no room for the usual step, a rule of its own says how large it gets; but never smaller than without it.</summary>
        [Test]
        public void NoTextGetsSmallerWithLargerText()
        {
            var sizes = Sizes();
            foreach (var (selector, size) in sizes.Where(s => s.selector.StartsWith(".large-text")))
            {
                string without = selector.Substring(".large-text".Length).Trim();
                var normal = sizes.Where(s => s.selector == without).ToList();
                Assert.IsNotEmpty(normal, selector + " belongs to nothing");
                Assert.GreaterOrEqual(Normal(size), normal.Max(s => Normal(s.size)), selector);
            }
        }
    }
}
