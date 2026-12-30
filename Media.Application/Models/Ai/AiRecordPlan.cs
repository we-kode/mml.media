using Media.Application.Models.Library;
using Media.Application.Types.Ai;
using System;

namespace Media.Application.Models.Ai;

/// <summary>
/// What the AI processing does with one record.
/// </summary>
/// <param name="RecordId">The record.</param>
/// <param name="Title">The current title.</param>
/// <param name="FilePath">Path of the audio file.</param>
/// <param name="Transcribe">Whether the genre of the record is transcribed.</param>
/// <param name="Prompt">The prompt the transcript is prepared with or null if it is only transcribed.</param>
/// <param name="GenerateTitle">Whether the title may be replaced by a generated one.</param>
/// <param name="TitleMode">What the title is created from.</param>
/// <param name="Owned">Whether the record belongs to this instance, so its metadata may be changed.</param>
/// <param name="Duration">Duration of the audio.</param>
/// <param name="Language">Codes of the languages of the record or null.</param>
public record AiRecordPlan(Guid RecordId, string Title, string FilePath, bool Transcribe, AiPrompt? Prompt, bool GenerateTitle,
  AiTitleMode TitleMode = AiTitleMode.Content, bool Owned = true, TimeSpan Duration = default, string? Language = null);
