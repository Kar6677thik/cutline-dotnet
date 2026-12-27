using System.Numerics;

namespace Cutline.Core.Domain;

/// <summary>A combination of edit groups, named by their position in the exercise. The empty set is the baseline.</summary>
public readonly record struct EditSet
{
    private readonly uint _members;

    private EditSet(uint members) => _members = members;

    public static EditSet Empty => default;

    public int Count => BitOperations.PopCount(_members);

    /// <summary>Positions of the applied groups, in increasing order.</summary>
    public IEnumerable<int> Positions
    {
        get
        {
            for (uint rest = _members; rest != 0; rest &= rest - 1)
            {
                yield return BitOperations.TrailingZeroCount(rest);
            }
        }
    }

    /// <summary>The sets that differ by leaving out exactly one group.</summary>
    public IEnumerable<EditSet> DirectSubsets
    {
        get
        {
            uint members = _members;
            return Positions.Select(position => new EditSet(members & ~(1u << position)));
        }
    }

    public static EditSet Of(IEnumerable<int> positions) =>
        new(positions.Aggregate(0u, (members, position) => members | (1u << position)));

    public static EditSet Full(int groupCount) => new((1u << groupCount) - 1);

    /// <summary>Every combination of a number of groups, smaller ones first.</summary>
    public static IEnumerable<EditSet> All(int groupCount) =>
        Enumerable.Range(0, 1 << groupCount).Select(members => new EditSet((uint)members)).OrderBy(set => set.Count);

    public bool Contains(int position) => (_members & (1u << position)) != 0;

    public bool IsProperSubsetOf(EditSet other) => _members != other._members && (_members & other._members) == _members;
}
