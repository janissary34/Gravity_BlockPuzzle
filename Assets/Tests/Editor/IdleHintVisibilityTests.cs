using GravityPuzzle.Config;
using NUnit.Framework;
using UnityEditor;

namespace GravityPuzzle.Tests.Editor
{
    /// <summary>
    /// The idle hint must read clearly on a phone: a 2% breath with a faint
    /// shine was reported as invisible.
    /// </summary>
    public sealed class IdleHintVisibilityTests
    {
        private const string TweenConfigPath = "Assets/TweenConfig.asset";

        [Test]
        public void IdleHintPulse_IsClearlyVisible()
        {
            TweenConfig tween = AssetDatabase.LoadAssetAtPath<TweenConfig>(TweenConfigPath);
            Assert.That(tween, Is.Not.Null, TweenConfigPath);
            Assert.That(tween.IdleHintScaleMultiplier, Is.GreaterThanOrEqualTo(1.05f), "Hint piece barely changes size.");
            Assert.That(tween.IdleHintTintStrength, Is.GreaterThanOrEqualTo(.2f), "Hint shine is too faint.");
        }
    }
}
