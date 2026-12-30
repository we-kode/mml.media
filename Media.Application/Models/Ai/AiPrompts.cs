using Media.Application.Models.Library;
using Media.Application.Types.Ai;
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
    - Line breaks and empty lines of the transcript mark pauses. They are a hint for lines and sections, but may be wrong.
    - Answer in the language of the transcript.
    - Correct spelling, grammar and punctuation, but keep the wording and meaning.
    - Do not invent content, do not add comments, explanations or a title.
    - Use plain text without Markdown. Write normal lines without any mark in front.
    - Only if sections are asked for above, put a label in square brackets alone on its own line before each section. Otherwise use no labels.
    - Only if quotes are asked for above, start each quote with "> ". Only if key points are asked for above, start each with "- ".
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
        You format the lyrics of a song. First compare all blocks of the lyrics with each other, then answer only with the formatted lyrics.
        - The chorus is the block, which returns at least once with nearly the same words. The transcript may spell the repetitions slightly differently, it is still the same chorus.
        - The chorus often follows a verse or precedes the next one without a pause. Split a block of the transcript there, so the chorus is a section of its own every time it is sung.
        - Compare the repetitions of the chorus line by line. Where they differ only by words, which sound alike, one of them was misheard: choose the wording, which makes most sense, and write it in every repetition.
        - A verse is a block, whose words change. Number the verses in their order. A verse sung again with the same words keeps its number.
        - Without a returning block there is no chorus. Then label only verses.
        - Label a block as intro, bridge or outro only, if it is clearly neither verse nor chorus, never because you are unsure.
        - The same block always gets the same label. Never put lines of the chorus into a verse or the other way round.
        - Write every repetition out completely at its place, exactly as often as it is in the transcript. Do not add repetitions.
        - Put every line of the lyrics on its own line and separate the sections by an empty line.
        - The labels are in the language of the lyrics: German lyrics get [Strophe 1] and [Refrain], Russian lyrics [Куплет 1] and [Припев], Ukrainian lyrics [Куплет 1] and [Приспів], English lyrics [Verse 1] and [Chorus], lyrics in any other language the usual words of that language.
        """,
    },
    new()
    {
      TemplateId = PoemId,
      Name = "Poem",
      Mode = AiPromptMode.Format,
      BuiltIn = true,
      Prompt = """
        You format a recited poem. First find the rhymes, the metre and the returning lines of the whole poem, then answer only with the formatted poem.
        - Put every verse line on its own line. A line usually ends at a rhyme or where the metre starts again. A pause in the middle of a line does not end it.
        - Separate the stanzas by an empty line. The stanzas of a poem usually have the same number of lines and the same rhyme scheme. Use this, if the pauses contradict each other.
        - If the poem has no rhymes and no regular metre, follow the pauses and the sentences.
        - Keep returning lines or stanzas, e.g. a refrain, at every place, exactly as often as they are in the transcript. Do not add repetitions.
        - A poem gets no labels and no numbers, only empty lines between the stanzas.
        - Leave out only spoken announcements before or after the poem, e.g. its title and author, never lines of the poem.
        """,
    },
    new()
    {
      TemplateId = SpeechId,
      Name = "Speech",
      Mode = AiPromptMode.Summarize,
      BuiltIn = true,
      Prompt = """
        You summarise a speech in three sections. Write everything in the language in which the speech was given, never in another language.
        - The first section is a short summary of the whole speech in a few sentences. Describe what is said, not who greets whom.
        - The second section is the line of argument as ordered key points in the order of the speech, each on its own line starting with "- ". Leave out greetings and announcements.
        - The third section are the most important statements as verbatim quotes, each on its own line starting with "> " and without quotation marks. Choose at most five short ones and leave out repeated or broken words of the speaker.
        - The labels are in the language of the speech: a German speech gets [Zusammenfassung], [Roter Faden] and [Zitate], a Russian one [Краткое содержание], [Ход мысли] and [Цитаты], a Ukrainian one [Короткий зміст], [Хід думки] and [Цитати], an English one [Summary], [Common thread] and [Quotes], a speech in any other language the usual words of that language.
        """,
    },
  ];

  /// <summary>
  /// Instruction which builds the outline of a long recording part by part.
  /// </summary>
  public const string Outline = """
    You build a compact outline of one audio recording, whose transcript is given in parts.
    Update the given outline with the given part and return only the updated outline in at most 300 words. Write it in the language of the transcript, never in another language.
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
  /// Returns the instruction, which names the returning lines of the text, or an empty text without such lines.
  /// </summary>
  /// <param name="lines">The lines, which return with nearly the same words.</param>
  /// <param name="first">The first line of the text.</param>
  public static string Returning(IList<string> lines, string first) => lines.Count == 0 ? string.Empty : $"""


    These lines return later in the transcript with nearly the same words, so they belong to a chorus or refrain. A block without any of them is no chorus:
    {string.Join("\n", lines)}{(lines.Contains(first) ? string.Empty : $"\nThe first block, which starts with \"{first}\", does not return, so it is no chorus.")}
    """;

  /// <summary>
  /// Returns the instruction added when a text is formatted again, because the last answer left out or repeated content.
  /// </summary>
  /// <param name="answered">Number of words of the last answer.</param>
  /// <param name="expected">Number of words of the transcript.</param>
  public static string Incomplete(int answered, int expected) => $"""


    Your last answer was rejected: it has {answered} words without labels, but the transcript has {expected}. It {(answered < expected ? "left out content, e.g. repetitions" : "repeats or adds content, which is not in the transcript")}.
    Go through the transcript from the start to the end and write every line of it exactly once, except what you are told to leave out.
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
    Create one title for the whole audio recording described below. Write it in the language of the content, never in another language.
    Return only the title, at most seven words, on one line, without quotes or punctuation at the end.
    The title names the topic or the central statement of the whole recording, not its first words.
    """;

  /// <summary>
  /// Instruction which detects the languages of a text.
  /// </summary>
  public const string Language = """
    Detect the languages in which the given transcript of an audio recording is spoken or sung.
    Return only their ISO 639-1 codes separated by commas, the main language first, e.g. de or de,ru.
    Leave out languages of single words, names and quotes. Return nothing, if the language is not recognisable.
    """;

  /// <summary>
  /// Returns the prompt for the image model, which creates a cover.
  /// </summary>
  /// <param name="description">What the cover should look like or stand for.</param>
  public static string CoverImage(string description) =>
    $"Square cover artwork for an audio recording, filling the whole image, no frame, no text unless the description asks for it. Description: {description}";

  /// <summary>
  /// Instruction which turns the description of a cover into an English one for the image model.
  /// </summary>
  public const string CoverDescription =
    """
    You turn the description of a cover image into an English prompt for an image generator.
    - The description can contain typing errors like swapped letters. Read such words as the most similar real word (e.g. "gerün" is "grün", green) and leave no word of another language, except the text to be written on the image.
    - Keep every object, color and relation. Add no other objects.
    - Start with the main object and describe the picture itself, never write "the cover" or "the image".
    - If objects are combined, say plainly how, e.g. "a single flat symbol that is both a heart and a dove, the wing grows out of the heart".
    - Name colors in simple English words and say what they belong to.
    - Text which shall be written on the image stays exactly as it is in double quotes: with the large text "...". If none is wanted, do not mention text at all.
    Answer only with the prompt in one or two sentences.
    """;

  /// <summary>
  /// Returns the built-in template of the id or null.
  /// </summary>
  /// <param name="templateId">Id of the template.</param>
  public static AiPromptTemplate? FindBuiltIn(Guid templateId) => BuiltIn.FirstOrDefault(t => t.TemplateId == templateId);
}
