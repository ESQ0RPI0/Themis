using Themis.Common.Attributes;
using Themis.Common.Exceptions;

namespace Themis.Tests;

[TestClass]
public sealed class MappingAttributeInspectorTests
{
    [TestMethod]
    public void GetAttributes_WhenTypeAndMemberArePermissive_ReturnsBothAttributeSets()
    {
        var inspector = new MappingAttributeInspector();
        var member = typeof(AnnotatedInput).GetProperty(nameof(AnnotatedInput.Value))
            ?? throw new InvalidOperationException("Test property is missing.");

        var attributes = inspector.GetAttributes(typeof(AnnotatedInput), member);

        Assert.HasCount(3, attributes);
        Assert.IsTrue(attributes.Any(static attribute => attribute is MappingAttribute));
        Assert.IsTrue(attributes.Any(static attribute => attribute is IncludePreviousResultsAttribute));
    }

    [TestMethod]
    public void GetKeys_WhenMemberDeclaresKeys_OverridesTypeKeys()
    {
        var inspector = new MappingAttributeInspector();
        var member = typeof(AnnotatedInput).GetProperty(nameof(AnnotatedInput.Value))
            ?? throw new InvalidOperationException("Test property is missing.");

        var keys = inspector.GetKeys(typeof(AnnotatedInput), member);

        CollectionAssert.AreEqual(new[] { "member-scenario" }, keys.ToArray());
    }

    [TestMethod]
    public void GetRepetitionCount_WhenMemberHasRepeatRule_ReturnsConfiguredCount()
    {
        var inspector = new MappingAttributeInspector();
        var member = typeof(RepeatedInput).GetProperty(nameof(RepeatedInput.Score))
            ?? throw new InvalidOperationException("Test property is missing.");

        var count = inspector.GetRepetitionCount(member);

        Assert.AreEqual(3, count);
    }

    [TestMethod]
    public void GetAttributes_WhenCustomPermissiveAttributesAreRepeated_ReturnsAllCustomRules()
    {
        var inspector = new MappingAttributeInspector();

        var attributes = inspector.GetAttributes(typeof(CustomAnnotatedInput));

        Assert.HasCount(2, attributes);
        Assert.HasCount(2, attributes.OfType<CustomPermissiveAttribute>());
    }

    [TestMethod]
    public void GetAttributes_WhenClassIsIgnored_ThrowsThemisMappingException()
    {
        var inspector = new MappingAttributeInspector();

        Assert.ThrowsExactly<ThemisMappingException>(
            () => inspector.GetAttributes(typeof(IgnoredInput)));
    }

    [TestMethod]
    public void GetAttributes_WhenMemberIsIgnored_ThrowsThemisMappingException()
    {
        var inspector = new MappingAttributeInspector();
        var member = typeof(IgnoredMemberInput).GetProperty(nameof(IgnoredMemberInput.Value))
            ?? throw new InvalidOperationException("Test property is missing.");

        Assert.ThrowsExactly<ThemisMappingException>(
            () => inspector.GetAttributes(typeof(IgnoredMemberInput), member));
    }

    [IncludePreviousResults, Mapping("type-scenario")]
    private sealed class AnnotatedInput
    {
        [Mapping("member-scenario")]
        public string Value { get; init; } = string.Empty;
    }

    private sealed class RepeatedInput
    {
        [RepeatAndAverage(3)]
        public double Score { get; init; }
    }

    [CustomPermissive("first"), CustomPermissive("second")]
    private sealed class CustomAnnotatedInput;

    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Property, AllowMultiple = true)]
    private sealed class CustomPermissiveAttribute(string name) : PermissiveAttribute
    {
        public string Name { get; } = name;
    }

    [Themis.Common.Attributes.Ignore]
    private sealed class IgnoredInput;

    private sealed class IgnoredMemberInput
    {
        [Themis.Common.Attributes.Ignore]
        public string Value { get; init; } = string.Empty;
    }
}
