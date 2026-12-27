using Cutline.Core.Domain;
using static Cutline.Core.Tests.Mysteries;

namespace Cutline.Core.Tests;

public sealed class ExerciseTests
{
    [Fact]
    public void Materialize_applies_only_the_chosen_edits_whatever_their_length()
    {
        Exercise exercise = Mystery(groups:
        [
            Group("shorter", Edit("<0>", string.Empty)),
            Group("longer", Edit("<1>", "a much longer text with <0> in it")),
            Group("both", Edit("<2>", "x"), Edit("App.slnx", "y", "src/B.cs")),
        ], files: new Dictionary<string, string>(Files) { ["src/B.cs"] = "see App.slnx" });

        Assert.Equal(exercise.Files, exercise.Materialize(EditSet.Empty));
        Assert.Equal("a  b <1> c <2> d <3> e <4> f <5>", exercise.Materialize(Set(0))["src/A.cs"]);
        IReadOnlyDictionary<string, string> all = exercise.Materialize(EditSet.Full(3));
        Assert.Equal("a  b a much longer text with <0> in it c x d <3> e <4> f <5>", all["src/A.cs"]);
        Assert.Equal("see y", all["src/B.cs"]);
        Assert.Equal("a <0> b <1> c <2> d <3> e <4> f <5>", exercise.Files["src/A.cs"]);
    }

    [Fact]
    public void Adjacent_spans_are_independent() => Assert.Equal(
        "a XY<1> c <2> d <3> e <4> f <5>",
        Mystery(groups: [Group("a", Edit("<0>", "X")), Group("b", Edit(" b ", "Y"))]).Materialize(EditSet.Full(2))["src/A.cs"]);

    [Theory]
    [InlineData(0, "0 edit groups")]
    [InlineData(7, "7 edit groups")]
    public void One_to_six_groups_are_supported(int count, string problem) => AssertRejected(
        problem, () => Mystery(groups: [.. Enumerable.Range(0, count).Select(position => Group($"g{position}", Edit($"<{position}>")))]));

    [Fact]
    public void Overlapping_spans_are_rejected_between_and_inside_groups()
    {
        AssertRejected("overlap", () => Mystery(groups: [Group("a", Edit("<0> b")), Group("b", Edit("b <1>"))]));
        AssertRejected("overlap", () => Mystery(groups: [Group("a", Edit("<0> b <1>"), Edit("b"))]));
        AssertRejected("overlap", () => Mystery(groups: [Group("a", Edit("<0>")), Group("b", Edit("<0>", "other"))]));
    }

    [Fact]
    public void Edits_must_name_one_known_span()
    {
        AssertRejected("does not occur", () => Mystery(groups: [Group("a", Edit("missing"))]));
        AssertRejected("more than once", () => Mystery(groups: [Group("a", Edit("twice", file: "src/B.cs"))]));
        AssertRejected("not in the baseline", () => Mystery(groups: [Group("a", Edit("<0>", file: "src/C.cs"))]));
        AssertRejected("not in the baseline", () => Mystery(groups: [Group("a", Edit("<0>", file: "../src/A.cs"))]));
        AssertRejected("only .cs files", () => Mystery(groups: [Group("a", Edit("<Solution />", file: "App.slnx"))]));
        AssertRejected("changes nothing", () => Mystery(groups: [Group("a", Edit(string.Empty))]));
        AssertRejected("changes nothing", () => Mystery(groups: [Group("a", Edit("<0>", "<0>"))]));
    }

    [Fact]
    public void Groups_need_distinct_names_titles_and_edits()
    {
        AssertRejected("not a valid group id", () => Mystery(groups: [Group("A b", Edit("<0>"))]));
        AssertRejected("defined twice", () => Mystery(groups: [Group("a", Edit("<0>")), Group("a", Edit("<1>"))]));
        AssertRejected("has no edit", () => Mystery(groups: [Group("a")]));
        AssertRejected("needs a title", () => Mystery(groups: [Group("a", Edit("<0>")) with { Title = "two\nlines" }]));
        AssertRejected("needs a name", () => Mystery(groups: [Group("a", Edit("<0>") with { Name = " " })]));
    }

    [Fact]
    public void Target_solution_and_name_are_checked()
    {
        EditGroup[] groups = [Group("a", Edit("<0>"))];
        AssertRejected("not a fully qualified test name", () => Mystery(groups, target: Target with { Test = "Ships_free" }));
        AssertRejected("not a fully qualified test name", () => Mystery(groups, target: Target with { Test = "A.B.C|Name~D" }));
        AssertRejected("is not supported", () => Mystery(groups, target: Target with { Signature = Signature with { Assertion = "Assert.True" } }));
        AssertRejected("not in normalized form", () => Mystery(groups, target: Target with { Signature = Signature with { Actual = "5.00 " } }));
        AssertRejected("expects the actual value", () => Mystery(groups, target: Target with { Signature = Signature with { Actual = "0.00" } }));
        AssertRejected("is not an .slnx file", () => Mystery(groups, solution: "Other.slnx"));
        AssertRejected("is not an .slnx file", () => Mystery(groups, solution: "src/A.cs"));
        AssertRejected("not a valid exercise name", () => Mystery(groups, name: "../x"));
    }

    [Theory]
    [InlineData("src/A.cs", true)]
    [InlineData(".gitignore", true)]
    [InlineData("../A.cs", false)]
    [InlineData("src/../../A.cs", false)]
    [InlineData("./A.cs", false)]
    [InlineData("/etc/passwd", false)]
    [InlineData("C:/A.cs", false)]
    [InlineData("src\\A.cs", false)]
    [InlineData("src//A.cs", false)]
    [InlineData("src/A.cs.", false)]
    [InlineData("src/A.cs:stream", false)]
    [InlineData("", false)]
    public void Only_portable_paths_inside_the_fixture_are_accepted(string path, bool accepted)
    {
        Assert.Equal(accepted, Exercise.IsPortablePath(path));
        if (!accepted)
        {
            AssertRejected("not a portable path", () => Mystery(
                groups: [Group("a", Edit("<0>"))], files: new Dictionary<string, string>(Files) { [path] = string.Empty }));
        }
    }

    [Fact]
    public void Two_spellings_of_one_path_are_rejected() => AssertRejected("two spellings", () => Mystery(
        groups: [Group("a", Edit("<0>"))], files: new Dictionary<string, string>(Files) { ["src/a.cs"] = string.Empty }));

    [Fact]
    public void Groups_are_found_by_id()
    {
        Exercise exercise = Mystery(groupCount: 3);

        Assert.Equal(Set(0, 2), exercise.SetOf(["g2", "g0"]));
        Assert.Equal(["g0", "g2"], exercise.NamesOf(Set(0, 2)));
        Assert.Throws<InvalidRequestException>(() => exercise.SetOf(["g9"]));
        Assert.Throws<InvalidRequestException>(() => exercise.SetOf(["g1", "g1"]));
        Assert.Throws<InvalidRequestException>(() => exercise.SetOf([]));
    }

    private static void AssertRejected(string problem, Func<Exercise> create) =>
        Assert.Contains(problem, Assert.Throws<InvalidRequestException>(create).Message, StringComparison.Ordinal);
}
