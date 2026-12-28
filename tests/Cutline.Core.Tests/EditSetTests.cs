using Cutline.Core.Domain;
using static Cutline.Core.Tests.Mysteries;

namespace Cutline.Core.Tests;

public sealed class EditSetTests
{
    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 8)]
    [InlineData(6, 64)]
    public void All_lists_every_combination_once_by_size(int groupCount, int combinations)
    {
        EditSet[] all = [.. EditSet.All(groupCount)];

        Assert.Equal(combinations, all.Distinct().Count());
        Assert.Equal(combinations, all.Length);
        Assert.Equal(all.Select(set => set.Count).Order(), all.Select(set => set.Count));
        Assert.Equal((EditSet.Empty, EditSet.Full(groupCount)), (all[0], all[^1]));
    }

    [Fact]
    public void Direct_subsets_leave_out_one_group_each()
    {
        Assert.Equal([Set(2, 5), Set(0, 5), Set(0, 2)], Set(0, 2, 5).DirectSubsets);
        Assert.Empty(EditSet.Empty.DirectSubsets);
    }

    [Fact]
    public void Proper_subset_excludes_the_set_itself()
    {
        Assert.True(Set(1).IsProperSubsetOf(Set(1, 2)));
        Assert.True(EditSet.Empty.IsProperSubsetOf(Set(1)));
        Assert.False(Set(1).IsProperSubsetOf(Set(1)));
        Assert.False(Set(0).IsProperSubsetOf(Set(1, 2)));
    }

    [Fact]
    public void Members_are_ordered_and_order_of_creation_does_not_matter()
    {
        Assert.Equal([1, 4], Set(4, 1).Positions);
        Assert.Equal(Set(1, 4), Set(4, 1));
        Assert.True(Set(4, 1).Contains(4));
        Assert.False(Set(4, 1).Contains(0));
    }
}
