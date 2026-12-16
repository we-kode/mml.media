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
public record AiRecordPlan(Guid RecordId, string Title, string FilePath, bool Transcribe, AiPrompt? Prompt, bool GenerateTitle);
