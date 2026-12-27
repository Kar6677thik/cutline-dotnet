using System.Text.Json.Nodes;
using Cutline.Core.Domain;
using Cutline.Tests.Shared;

namespace Cutline.Trials.Tests;

public sealed class ExerciseReaderTests : IDisposable
{
    private readonly CheckoutExercise _checkout = new();
    private readonly ExerciseReader _reader = new();

    public void Dispose() => _checkout.Dispose();

    [Fact]
    public void Bundled_exercise_is_valid()
    {
        Exercise exercise = _reader.Read(_checkout.Root);

        Assert.Equal(("checkout", "10.0.401"), (exercise.Name, exercise.Sdk));
        Assert.Equal(
            ["tax", "eligibility-basis", "express-fee", "coupon-cap", "free-shipping-threshold", "currency-label"],
            exercise.Groups.Select(group => group.Id));
        Assert.DoesNotContain(CheckoutExercise.ManifestName, exercise.Files.Keys);
        Assert.Contains(
            "eligible = subtotal - discount;", exercise.Materialize(EditSet.Full(6))[CheckoutExercise.Calculator], StringComparison.Ordinal);
    }

    [Fact]
    public void Build_output_and_git_state_are_ignored()
    {
        _checkout.Repository.Write("src/Checkout/bin/Debug/x.dll", "x");
        _checkout.Repository.Write("src/Checkout/obj/project.assets.json", "x");

        Assert.All(_reader.Read(_checkout.Root).Files.Keys, path => Assert.DoesNotMatch("(^|/)(bin|obj|\\.git)/", path));
    }

    [Fact]
    public void Changed_missing_and_additional_files_are_rejected()
    {
        _checkout.Repository.Write("Directory.Build.targets", "<Project />");
        AssertRejected("'Directory.Build.targets' is not in the baseline");
        _checkout.Repository.Delete("Directory.Build.targets");

        _checkout.Repository.Append(CheckoutExercise.Rates, "// changed\n");
        AssertRejected("'src/Checkout/Rates.cs' does not match the hash");

        _checkout.Repository.Delete(CheckoutExercise.Rates);
        AssertRejected("baseline file 'src/Checkout/Rates.cs' is missing");
    }

    [Theory]
    [InlineData("../outside.cs")]
    [InlineData("/etc/hostname")]
    [InlineData("src/../../outside.cs")]
    [InlineData("C:\\Windows\\win.ini")]
    public void Paths_outside_the_fixture_are_rejected(string path)
    {
        _checkout.ChangeManifest(manifest => manifest["baseline"]!.AsObject()[path] = new string('0', 64));

        AssertRejected("is not a portable path inside the fixture");
    }

    [Fact]
    public void Edits_outside_the_fixture_are_rejected()
    {
        _checkout.ChangeManifest(manifest => manifest["groups"]![0]!["edits"]![0]!["file"] = "../Rates.cs");

        AssertRejected("which is not in the baseline");
    }

    [Fact]
    public void Links_are_rejected_before_anything_is_read()
    {
        DirectoryInfo elsewhere = Directory.CreateTempSubdirectory("cutline-outside-");
        string outside = Path.Combine(elsewhere.FullName, "Rates.cs");
        string rates = Path.Combine(_checkout.Root, CheckoutExercise.Rates);
        File.Move(rates, outside);
        try
        {
            File.CreateSymbolicLink(rates, outside); // The content still matches the hash.
            AssertRejected("'src/Checkout/Rates.cs' is a link");
            File.Delete(rates);

            string linked = Path.Combine(_checkout.Root, "linked");
            Directory.CreateSymbolicLink(linked, elsewhere.FullName);
            AssertRejected("'linked' is a link");
            Directory.Delete(linked);
        }
        finally
        {
            elsewhere.Delete(recursive: true);
        }
    }

    [Fact]
    public void Overlapping_spans_and_wrong_group_counts_are_rejected()
    {
        JsonObject Same(string id) => CheckoutExercise.Culprit(id);

        _checkout.Redefine(Same("one"), Same("two"));
        AssertRejected("overlap");
        _checkout.Redefine();
        AssertRejected("0 edit groups");
        _checkout.Redefine([.. Enumerable.Range(1, 7).Select(number => Same($"g{number}"))]);
        AssertRejected("7 edit groups");
    }

    [Fact]
    public void Manifest_fields_are_a_closed_list()
    {
        string path = Path.Combine(_checkout.Root, CheckoutExercise.ManifestName);
        string original = File.ReadAllText(path);
        void AssertVariant(string oldText, string newText)
        {
            Assert.Contains(oldText, original, StringComparison.Ordinal);
            File.WriteAllText(path, original.Replace(oldText, newText, StringComparison.Ordinal));
            AssertRejected(CheckoutExercise.ManifestName);
        }

        AssertVariant("\"seed\": 20261227,", "\"seed\": 20261227, \"command\": \"rm -rf /\",");
        AssertVariant("\"seed\": 20261227,", string.Empty);
        AssertVariant("\"seed\": 20261227,", "\"seed\": 20261227, \"seed\": 1,");
        AssertVariant("\"seed\": 20261227,", "\"seed\": \"20261227\",");
        AssertVariant("\"schemaVersion\": 1,", "\"schemaVersion\": 2,");
        AssertVariant("\"solution\": \"Checkout.slnx\",", "\"solution\": null,");
        AssertVariant("\"groups\": [", "\"groups\": [null,");
        AssertVariant("{", "not json {");
    }

    [Fact]
    public void Sdk_must_be_fixed_by_the_fixture()
    {
        _checkout.ChangeManifest(manifest => manifest["sdk"] = "10.0.400");
        AssertRejected("global.json must fix SDK '10.0.400'");

        _checkout.ChangeManifest(manifest => manifest["sdk"] = "10.0.401");
        _checkout.Repository.Replace("global.json", "disable", "latestMajor");
        _checkout.ChangeManifest(manifest => manifest["baseline"]!["global.json"] = _checkout.Hash("global.json"));
        AssertRejected("with rollForward 'disable'");

        _checkout.Repository.Write("global.json", "nonsense");
        _checkout.ChangeManifest(manifest => manifest["baseline"]!["global.json"] = _checkout.Hash("global.json"));
        AssertRejected("global.json must fix SDK");
    }

    [Fact]
    public void Unsupported_content_is_rejected()
    {
        File.WriteAllBytes(Path.Combine(_checkout.Root, CheckoutExercise.Rates), [0xff, 0xfe, 0x00]);
        _checkout.ChangeManifest(manifest => manifest["baseline"]![CheckoutExercise.Rates] = _checkout.Hash(CheckoutExercise.Rates));
        AssertRejected("is not UTF-8 text");

        _checkout.Repository.Write(CheckoutExercise.Rates, new string('x', 300 * 1024));
        AssertRejected("is larger than 256 KiB");
    }

    [Fact]
    public void Folder_without_an_exercise_is_rejected()
    {
        Assert.Throws<InvalidRequestException>(() => _reader.Read(Path.Combine(_checkout.Root, "nowhere")));
        _checkout.Repository.Delete(CheckoutExercise.ManifestName);
        AssertRejected("it has no whodunit.json");
    }

    [Fact]
    public void Fingerprint_sees_content_times_and_git_state()
    {
        string first = _reader.Fingerprint(_checkout.Root);
        Assert.Equal(first, _reader.Fingerprint(_checkout.Root));

        string rates = Path.Combine(_checkout.Root, CheckoutExercise.Rates);
        File.SetLastWriteTimeUtc(rates, new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        string touched = _reader.Fingerprint(_checkout.Root);
        _checkout.Repository.Git("tag", "v1");
        string tagged = _reader.Fingerprint(_checkout.Root);
        _checkout.Repository.Write("new.txt", "new");

        Assert.Equal(4, new HashSet<string> { first, touched, tagged, _reader.Fingerprint(_checkout.Root) }.Count);
    }

    private void AssertRejected(string problem) =>
        Assert.Contains(problem, Assert.Throws<InvalidRequestException>(() => _reader.Read(_checkout.Root)).Message, StringComparison.Ordinal);
}
