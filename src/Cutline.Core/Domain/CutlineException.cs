namespace Cutline.Core.Domain;

/// <summary>Base of every failure Cutline reports deliberately, so the entrypoint can tell them from defects.</summary>
public abstract class CutlineException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>The request itself is wrong and the user can fix it by changing the arguments.</summary>
public sealed class InvalidRequestException(string message, Exception? innerException = null)
    : CutlineException(message, innerException);

/// <summary>The request is fine, but git, the SDK or the solution cannot be read, so no honest result exists.</summary>
public sealed class EnvironmentFailureException(string message, Exception? innerException = null)
    : CutlineException(message, innerException);
