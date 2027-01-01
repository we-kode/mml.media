using Media.Application.Types.Ai;
using System;

namespace Media.Application.Models.Ai;

/// <summary>
/// The AI processing of the records of one genre or of the records without genre.
/// </summary>
public class AiGenreSetting
{
  /// <summary>The genre or null for the records without genre.</summary>
  public Guid? GenreId { get; set; }

  /// <summary>Name of the genre or null for the records without genre.</summary>
  public string? GenreName { get; set; }

  /// <summary>Whether the records are transcribed.</summary>
  public bool Transcribe { get; set; }

  /// <summary>The template the text is prepared with or null.</summary>
  public Guid? TemplateId { get; set; }

  /// <summary>The custom prompt, used if no template is set.</summary>
  public string? CustomPrompt { get; set; }

  /// <summary>How the text is prepared with the custom prompt.</summary>
  public AiPromptMode CustomMode { get; set; }

  /// <summary>What the titles of the records are created from.</summary>
  public AiTitleMode TitleMode { get; set; }
}
