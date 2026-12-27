using Cutline.Core.Application;
using Cutline.Core.Domain;
using Cutline.Tests.Shared;

namespace Cutline.MSBuild.Tests;

public sealed class GitChangeSourceTests : IDisposable
{
    private readonly FixtureRepository _repository = new();

    public void Dispose() => _repository.Dispose();

    [Fact]
    public async Task Clean_tree_has_no_changes()
    {
        RepositoryChanges result = await ReadAsync(_repository.BaseCommit);

        Assert.Equal(_repository.BaseCommit, result.Changes.BaseCommit);
        Assert.Empty(result.Changes.Files);
    }

    [Fact]
    public async Task Staged_unstaged_deleted_renamed_and_untracked_files_are_all_reported()
    {
        _repository.Append("src/Catalog/PriceList.cs", "// unstaged\n");
        _repository.Append("src/Identity/AccessPolicy.cs", "// staged\n");
        _repository.Git("add", "src/Identity/AccessPolicy.cs");
        _repository.Delete("tests/Api.Tests/QuoteHandlerTests.cs");
        _repository.Git("mv", "src/Api/QuoteHandler.cs", "src/Api/Quotes.cs");
        _repository.Write("notes/überblick plan.md", "untracked, with a space and a non-ASCII name\n");
        _repository.Write("src/Catalog/obj/ignored.txt", "ignored\n");

        RepositoryChanges result = await ReadAsync("HEAD");

        Assert.Equal(
            [
                new ChangedFile("notes/überblick plan.md", ChangeKind.Untracked),
                new ChangedFile("src/Api/QuoteHandler.cs", ChangeKind.Deleted),
                new ChangedFile("src/Api/Quotes.cs", ChangeKind.Added),
                new ChangedFile("src/Catalog/PriceList.cs", ChangeKind.Modified),
                new ChangedFile("src/Identity/AccessPolicy.cs", ChangeKind.Modified),
                new ChangedFile("tests/Api.Tests/QuoteHandlerTests.cs", ChangeKind.Deleted),
            ],
            result.Changes.Files.OrderBy(file => file.Path, StringComparer.Ordinal));
    }

    [Fact]
    public async Task Touched_but_identical_file_is_not_a_change_and_the_index_is_not_refreshed()
    {
        File.SetLastWriteTimeUtc(Path.Combine(_repository.Root, "src/Catalog/PriceList.cs"), new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        IReadOnlyList<string> before = _repository.Fingerprint();

        RepositoryChanges result = await ReadAsync("HEAD");

        Assert.Empty(result.Changes.Files);
        Assert.Equal(before, _repository.Fingerprint());
    }

    [Theory]
    [InlineData("no-such-revision")]
    [InlineData("--output=stolen.txt")]
    [InlineData("HEAD:src")]
    [InlineData(" ")]
    public async Task Bad_revision_is_an_invalid_request(string revision)
    {
        await Assert.ThrowsAsync<InvalidRequestException>(() => ReadAsync(revision));

        Assert.False(File.Exists(Path.Combine(_repository.Root, "stolen.txt")));
    }

    [Fact]
    public async Task Folder_outside_git_is_an_environment_failure()
    {
        DirectoryInfo outside = Directory.CreateTempSubdirectory("cutline-no-git-");
        try
        {
            await Assert.ThrowsAsync<EnvironmentFailureException>(() => new GitChangeSource().ReadAsync(
                Path.Combine(outside.FullName, "App.slnx"), "HEAD", TestContext.Current.CancellationToken));
        }
        finally
        {
            outside.Delete();
        }
    }

    private Task<RepositoryChanges> ReadAsync(string revision) =>
        new GitChangeSource().ReadAsync(_repository.Solution, revision, TestContext.Current.CancellationToken);
}
