using Media.Application.Types.Ai;
using System;
using System.ComponentModel.DataAnnotations;

namespace Media.API.Contracts.Ai;

/// <summary>
/// Request to change the AI processing of one genre or of the records without genre.
/// </summary>
public class AiGenreSettingRequest
{
  /// <summary>The genre or null for the records without genre.</summary>
  public Guid? GenreId { get; set; }

  /// <summary>Whether the records are transcribed.</summary>
  public bool Transcribe { get; set; }

  /// <summary>The template the text is prepared with or null.</summary>
  public Guid? TemplateId { get; set; }

  /// <summary>The custom prompt, used if no template is set.</summary>
  [MaxLength(20000)]
  public string? CustomPrompt { get; set; }

  /// <summary>How the text is prepared with the custom prompt.</summary>
  [EnumDataType(typeof(AiPromptMode))]
  public AiPromptMode CustomMode { get; set; }

  /// <summary>What the titles of the records are created from.</summary>
  [EnumDataType(typeof(AiTitleMode))]
  public AiTitleMode TitleMode { get; set; }
}
