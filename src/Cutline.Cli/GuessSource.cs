using Cutline.Core.Application;
using Cutline.Core.Domain;

namespace Cutline.Cli;

/// <summary>Takes the guess from the command line, or asks for it when a person is there to answer.</summary>
/// <param name="given">Group ids from <c>--guess</c>, or null.</param>
/// <param name="interactive">Whether input and messages are connected to a terminal.</param>
/// <param name="input">Where an answer comes from.</param>
/// <param name="messages">Where the question goes; never stdout, which carries only the report.</param>
internal sealed class GuessSource(IReadOnlyList<string>? given, bool interactive, TextReader input, TextWriter messages) : IGuessSource
{
    public static string[] Split(string guess) => guess.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    public async Task<EditSet?> AskAsync(Exercise exercise, CancellationToken cancellationToken)
    {
        if (given is not null)
        {
            return exercise.SetOf(given);
        }

        if (!interactive)
        {
            return null;
        }

        messages.WriteLine($"Which edits together break {exercise.Target.Test}?");
        foreach (EditGroup group in exercise.Groups)
        {
            messages.WriteLine($"  {group.Id}: {group.Title}");
        }

        while (true)
        {
            messages.Write("Your guess, separated by commas, or an empty line to skip: ");

            // Reading a terminal cannot be cancelled, so the wait is.
            string? answer = await Task.Run(input.ReadLine, cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(answer))
            {
                return null;
            }

            try
            {
                return exercise.SetOf(Split(answer));
            }
            catch (InvalidRequestException exception)
            {
                messages.WriteLine(exception.Message); // A typing mistake; ask again.
            }
        }
    }
}
