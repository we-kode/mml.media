using Media.Application.Types.Ai;
using System;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Ai;

/// <summary>
/// Request to create or change a prompt template.
/// </summary>
public class AiPromptTemplateRequest
{
  /// <summary>Id of the template to change or null to create one.</summary>
  public Guid? TemplateId { get; set; }

  /// <summary>Name of the template.</summary>
  [Required]
  [StringLength(100, MinimumLength = 1)]
  public string Name { get; set; } = string.Empty;

  /// <summary>The system prompt.</summary>
  [Required]
  [StringLength(20000, MinimumLength = 1)]
  public string Prompt { get; set; } = string.Empty;

  /// <summary>How the text is prepared.</summary>
  [EnumDataType(typeof(AiPromptMode))]
  public AiPromptMode Mode { get; set; }
}
