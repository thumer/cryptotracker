using FluentAssertions;

namespace CryptoTracker.Anmeldung.Tests;

/// <summary>
/// The tests of signing in come from the bookkeeping application and are kept word for word, so that both can be compared.
/// This gives them the few checks they use.
/// </summary>
internal static class Assert
{
    public static void AreEqual<T>(T expected, T actual, string message = "") => actual.Should().Be(expected, "{0}", message);

    public static void AreNotEqual<T>(T notExpected, T actual, string message = "") => actual.Should().NotBe(notExpected, "{0}", message);

    public static void Contains(string part, string text, string message = "") => text.Should().Contain(part, "{0}", message);

    public static void HasText(string text, string part, string message = "") => Contains(part, text, message);

    public static void DoesNotContain(string part, string text, string message = "") => text.Should().NotContain(part, "{0}", message);

    public static void HasCount<T>(int expected, IEnumerable<T> items) => items.Should().HaveCount(expected);

    public static void SameItems<T>(IEnumerable<T> expected, IEnumerable<T> actual, string message = "") => actual.Should().Equal(expected, message);

    public static void IsEmpty<T>(IEnumerable<T> items, string message = "") => items.Should().BeEmpty("{0}", message);

    public static void IsNotEmpty<T>(IEnumerable<T> items, string message = "") => items.Should().NotBeEmpty("{0}", message);

    public static void IsTrue([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool value, string message = "") => Xunit.Assert.True(value, message);

    public static void IsFalse([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(true)] bool value, string message = "") => Xunit.Assert.False(value, message);

    public static void IsNull(object? value, string message = "") => value.Should().BeNull("{0}", message);

    public static void IsNotNull([System.Diagnostics.CodeAnalysis.NotNull] object? value, string message = "") => Xunit.Assert.True(value is not null, message);

    public static void IsGreaterThan(int limit, int value) => value.Should().BeGreaterThan(limit);

    public static void IsGreaterThanOrEqualTo(int limit, int value) => value.Should().BeGreaterThanOrEqualTo(limit);

    public static T Throws<T>(Func<object?> action) where T : Exception => Xunit.Assert.ThrowsAny<T>(action);

    public static Task<T> ThrowsExactlyAsync<T>(Func<Task> action) where T : Exception => Xunit.Assert.ThrowsAsync<T>(action);
}
