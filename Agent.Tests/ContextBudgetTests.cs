using NUnit.Framework;
using Agent.Core.Context;

namespace Agent.Tests
{
    [TestFixture]
    public class ContextBudgetTests
    {
        [Test]
        public void Defaults_MatchAgreedPlan()
        {
            var budget = new ContextBudget();

            Assert.That(budget.ContextWindowSize, Is.EqualTo(409600));
            Assert.That(budget.ReserveFraction, Is.EqualTo(0.12));
            Assert.That(budget.CompactThresholdFraction, Is.EqualTo(0.85));
            Assert.That(budget.KeepRecentMessages, Is.EqualTo(6));
            Assert.That(budget.ToolResultMaxChars, Is.EqualTo(12000));
            Assert.That(budget.UseToolRole, Is.True);
            Assert.That(budget.MaxIterations, Is.EqualTo(8));
            Assert.That(budget.MaxStagnantRepeats, Is.EqualTo(3));
            Assert.That(budget.StagnantLoopNudge, Is.True);
            Assert.That(budget.AutoCompact, Is.True);
        }

        [Test]
        public void DerivedValues_AreComputedFromWindowAndFractions()
        {
            var budget = new ContextBudget();

            Assert.That(budget.ReserveTokens, Is.EqualTo(49152));
            Assert.That(budget.CompactThresholdTokens, Is.EqualTo(348160));
            Assert.That(budget.MaxInputTokens, Is.EqualTo(360448));
        }

        [Test]
        public void Default_WithZeroWindow_KeepsDefaultWindow()
        {
            var budget = ContextBudget.Default(0);

            Assert.That(budget.ContextWindowSize, Is.EqualTo(409600));
        }

        [Test]
        public void Default_WithPositiveWindow_OverridesWindow()
        {
            var budget = ContextBudget.Default(1000);

            Assert.That(budget.ContextWindowSize, Is.EqualTo(1000));
            Assert.That(budget.ReserveTokens, Is.EqualTo(120));
            Assert.That(budget.MaxInputTokens, Is.EqualTo(880));
        }

        [Test]
        public void MaxInputTokens_NeverFallsBelowOne()
        {
            var budget = new ContextBudget { ReserveFraction = 2.0 };

            Assert.That(budget.MaxInputTokens, Is.EqualTo(1));
        }
    }
}
