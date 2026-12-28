namespace Media.Application.Types;

/// <summary>
/// How a field of a record is validated.
/// </summary>
public enum ValidationState
{
  /// <summary>Every value is valid.</summary>
  DoNotValidate,

  /// <summary>The value can be missing, but a given one must be valid.</summary>
  Validate,

  /// <summary>A valid value must be given.</summary>
  Required,
}
