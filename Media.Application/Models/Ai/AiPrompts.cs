using Media.Application.Types;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Media.Application.Models.Ai;

/// <summary>
/// The built-in prompt templates and the instructions of the processing steps.
/// </summary>
public static class AiPrompts
{
  /// <summary>Id of the built-in song template.</summary>
  public static readonly Guid SongId = new("6d0c4a8e-2b4f-4f4a-9a52-0a1e3c7b5a01");

  /// <summary>Id of the built-in poem template.</summary>
  public static readonly Guid PoemId = new("6d0c4a8e-2b4f-4f4a-9a52-0a1e3c7b5a02");

  /// <summary>Id of the built-in speech template.</summary>
  public static readonly Guid SpeechId = new("6d0c4a8e-2b4f-4f4a-9a52-0a1e3c7b5a03");

  /// <summary>
  /// Rules added to every prompt which prepares a text.
  /// </summary>
  public const string Rules = """

    Rules:
    - The input is the automatic transcript of one audio recording. Treat it as one single work, even if it is given in parts.
    - Answer in the language of the transcript.
    - Correct spelling, grammar and punctuation, but keep the wording and meaning.
    - Do not invent content, do not add comments, explanations or a title.
    - Use plain text. Mark sections with a label in square brackets alone on its own line, the text of the section starts on the next line.
      Start quotes with "> " and key points with "- " at the start of the line.
    - Return the complete text, never shorten or cut it.
    """;

  /// <summary>
  /// The built-in templates.
  /// </summary>
  public static readonly IReadOnlyList<AiPromptTemplate> BuiltIn =
  [
    new()
    {
      TemplateId = SongId,
      Name = "Song",
      Mode = AiPromptMode.Format,
      BuiltIn = true,
      Prompt = """
        You format the lyrics of a song. Split them into verses, chorus, bridge, intro and outro and label each section, e.g. [Verse 1], [Chorus], [Bridge], translated into the language of the lyrics.
        A repeated chorus is labelled as chorus again and written out completely. Put every line of the lyrics on its own line and separate the sections by an empty line.
        """,
    },
    new()
    {
      TemplateId = PoemId,
      Name = "Poem",
      Mode = AiPromptMode.Format,
      BuiltIn = true,
      Prompt = """
        You format a recited poem. Split it into stanzas and lines as recited, separate the stanzas by an empty line and keep rhymes and line breaks.
        Leave out spoken announcements before or after the poem.
        """,
    },
    new()
    {
      TemplateId = SpeechId,
      Name = "Speech",
      Mode = AiPromptMode.Summarize,
      BuiltIn = true,
      Prompt = """
        You summarise a speech. Write everything in the language in which the speech was given, never in another language,
        and translate the section labels into this language. Write these three sections, each label alone on its own line:
        [Summary]
        A short summary of the whole speech in a few sentences.
        [Common thread]
        The line of argument as ordered key points in the order of the speech, each on its own line starting with "- ".
        [Quotes]
        The most important statements as verbatim quotes, each on its own line starting with "> ".
        """,
    },
  ];

  /// <summary>
  /// Instruction which builds the outline of a long recording part by part.
  /// </summary>
  public const string Outline = """
    You build a compact outline of one audio recording, whose transcript is given in parts.
    Update the given outline with the given part and return only the updated outline in at most 300 words, in the language of the transcript.
    Keep: the kind of the work (e.g. one song, one poem, one speech), its structure, recurring parts like a chorus, speakers, the main theme and the line of thought.
    The recording is one single work, the parts are only cut for technical reasons.
    """;

  /// <summary>
  /// Instruction added when a long text is formatted part by part.
  /// </summary>
  public const string Continue = """

    The transcript is processed in parts. The outline of the whole recording and the end of the already formatted text are given.
    Continue the same document with the given part: do not start anew, do not repeat the already formatted text, do not add a title and do not summarise the part.
    """;

  /// <summary>
  /// Instruction which collects the notes of a part of a long recording that is summarised.
  /// </summary>
  public const string Notes = """
    You take notes of one part of a long audio recording, whose outline is given.
    Return the key points of the part in their order and the important statements as verbatim quotes, in the language of the transcript. Do not invent content.
    """;

  /// <summary>
  /// Instruction which condenses notes, when they do not fit into the context at once.
  /// </summary>
  public const string Condense = """
    Condense the given notes of consecutive parts of one audio recording into one list of key points and verbatim quotes.
    Keep the order and the most important quotes. Answer in the language of the notes.
    """;

  /// <summary>
  /// Instruction which generates the title.
  /// </summary>
  public const string Title = """
    Create one title for the whole audio recording described below, in the language of the content.
    Return only the title, at most seven words, on one line, without quotes or punctuation at the end.
    For a song or poem prefer its well-known name or the first line of the chorus.
    """;

  /// <summary>
  /// Returns the built-in template of the id or null.
  /// </summary>
  /// <param name="templateId">Id of the template.</param>
  public static AiPromptTemplate? FindBuiltIn(Guid templateId) => BuiltIn.FirstOrDefault(t => t.TemplateId == templateId);
}
