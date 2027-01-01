using Media.Application.Types.Ai;
using System;

namespace Media.Application.Models.Ai;

/// <summary>
/// A prompt template, built-in or defined by an admin.
/// </summary>
public class AiPromptTemplate
{
  /// <summary>Id of the template.</summary>
  public Guid TemplateId { get; set; }

  /// <summary>Name of the template.</summary>
  public string Name { get; set; } = string.Empty;

  /// <summary>The system prompt.</summary>
  public string Prompt { get; set; } = string.Empty;

  /// <summary>How the text is prepared.</summary>
  public AiPromptMode Mode { get; set; }

  /// <summary>Whether the template is built-in and cannot be changed.</summary>
  public bool BuiltIn { get; set; }
}
