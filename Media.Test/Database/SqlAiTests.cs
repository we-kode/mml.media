using Media.Application.Constants;
using Media.Application.Contracts.Repositories;
using Media.Application.Contracts.Services;
using Media.Application.Models;
using Media.Application.Models.Ai;
using Media.Application.Models.Federation;
using Media.Application.Types;
using Media.DBContext;
using Media.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using System;
using System.Linq;
using System.Threading.Tasks;
using Xunit;

namespace Media.Test.Database;

/// <summary>
/// Runs against a PostgreSQL server, whose connection string is set in the environment variable MEDIA_TEST_DATABASE. Each test class run
/// creates and drops its own database. The vector tests also need the extension pgvector.
/// </summary>
public sealed class SqlAiTests : IAsyncLifetime
{
  private static readonly string? Server = Environment.GetEnvironmentVariable("MEDIA_TEST_DATABASE");
  private string connection = string.Empty;

  private ApplicationDBContext Context() =>
    new(new DbContextOptionsBuilder<ApplicationDBContext>().UseNpgsql(connection).Options);

  public async ValueTask InitializeAsync()
  {
    if (string.IsNullOrEmpty(Server))
    {
      return;
    }

    connection = new NpgsqlConnectionStringBuilder(Server) { Database = $"media_test_{Guid.NewGuid():N}" }.ConnectionString;
    using var context = Context();
    await context.Database.MigrateAsync();
  }

  public async ValueTask DisposeAsync()
  {
    if (string.IsNullOrEmpty(Server))
    {
      return;
    }

    NpgsqlConnection.ClearAllPools();
    using var context = Context();
    await context.Database.EnsureDeletedAsync();
  }

  private static void RequireDatabase() => Assert.SkipWhen(string.IsNullOrEmpty(Server), "MEDIA_TEST_DATABASE is not set.");

  private SqlRecordsRepository Records() => new(Context, new Mock<IGroupRepository>().Object);

  private async Task<Guid> AddRecord(string title, Guid? genreId = null, bool titleFromFileName = false, string? owner = null)
  {
    using var context = Context();
    var record = new DBContext.Models.Record
    {
      RecordId = Guid.NewGuid(),
      Title = title,
      Checksum = Guid.NewGuid().ToString("N"),
      FilePath = "/records/",
      Date = DateTime.UtcNow,
      GenreId = genreId,
      TitleFromFileName = titleFromFileName,
      OwnerInstance = owner ?? Env.INSTANCE,
    };
    context.Records.Add(record);
    await context.SaveChangesAsync();
    return record.RecordId;
  }

  private async Task<Guid> AddGenre(string name)
  {
    using var context = Context();
    var genre = new DBContext.Models.Genre { GenreId = Guid.NewGuid(), Name = name };
    context.Genres.Add(genre);
    await context.SaveChangesAsync();
    return genre.GenreId;
  }

  [Fact]
  public async Task List_FindsRecordsByTheirTranscript()
  {
    RequireDatabase();
    var song = await AddRecord("250101-001");
    await AddRecord("Other");
    new SqlTranscriptRepository(Context).Save(new Transcript { RecordId = song, RawText = "raw", PreparedText = "Amazing grace how sweet the sound" }, edited: false);

    var result = Records().List("sweet sound", new TagFilter(), false, []);

    var record = Assert.Single(result.Items);
    Assert.Equal(song, record.RecordId);
    Assert.True(record.HasTranscript);
  }

  [Fact]
  public async Task Next_StaysInTheRecordsFoundByTheirTranscript()
  {
    RequireDatabase();
    var first = await AddRecord("250101-001");
    await AddRecord("Other");
    var second = await AddRecord("250101-002");
    var semantic = await AddRecord("Speech");
    var transcripts = new SqlTranscriptRepository(Context);
    transcripts.Save(new Transcript { RecordId = first, RawText = "amazing grace" }, edited: false);
    transcripts.Save(new Transcript { RecordId = second, RawText = "grace and peace" }, edited: false);
    var filter = new TagFilter { SemanticMatches = [semantic] };
    var group = Guid.NewGuid();
    using (var context = Context())
    {
      var entity = new DBContext.Models.Group { GroupId = group, Name = "Group" };
      context.Groups.Add(entity);
      foreach (var record in context.Records.ToList())
      {
        record.Groups.Add(entity);
      }

      await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    var found = new[] { first, second, semantic };
    var next = Records().Next(first, "grace", filter, true, [group], false, false);
    var previous = Records().Previous(first, "grace", filter, true, [group], false);

    Assert.Contains(next!.RecordId, found);
    Assert.True(next.RecordId != first);
    Assert.True(previous == null || found.Contains(previous.RecordId));
    Assert.Equal(next.RecordId != semantic, next.HasTranscript);
  }

  [Fact]
  public async Task Next_OfAdminsKeepsTheFilter()
  {
    RequireDatabase();
    var first = await AddRecord("Song A");
    await AddRecord("Other");
    await AddRecord("Song B");

    var next = Records().Next(first, "Song", new TagFilter(), false, [], false, false);

    Assert.StartsWith("Song", next!.Title);
  }

  [Fact]
  public async Task List_FindsSemanticMatches()
  {
    RequireDatabase();
    var match = await AddRecord("Speech");
    await AddRecord("Other");

    var result = Records().List("forgiveness", new TagFilter { SemanticMatches = [match] }, false, []);

    Assert.Equal(match, Assert.Single(result.Items).RecordId);
  }

  [Fact]
  public async Task Save_NeverReplacesAnEditOfAnAdminAutomatically()
  {
    RequireDatabase();
    var id = await AddRecord("Song");
    var transcripts = new SqlTranscriptRepository(Context);
    Assert.True(transcripts.Save(new Transcript { RecordId = id, RawText = "transcribed" }, edited: false));
    Assert.True(transcripts.Save(new Transcript { RecordId = id, RawText = "transcribed", PreparedText = "fixed by admin" }, edited: true));

    Assert.False(transcripts.Save(new Transcript { RecordId = id, RawText = "transcribed", PreparedText = "prepared" }, edited: false));
    Assert.Equal("fixed by admin", transcripts.Get(id)!.PreparedText);
    Assert.NotNull(transcripts.Get(id)!.EditedAt);

    Assert.True(transcripts.Save(new Transcript { RecordId = id, RawText = "again" }, edited: false, force: true));
    Assert.Null(transcripts.Get(id)!.EditedAt);
    Assert.Single(Records().List("again", new TagFilter(), false, []).Items);
  }

  [Fact]
  public async Task Transcript_KeepsTheSegmentsUntilTheRawTextIsEdited()
  {
    RequireDatabase();
    var id = await AddRecord("Song");
    var transcripts = new SqlTranscriptRepository(Context);
    transcripts.Save(new Transcript
    {
      RecordId = id,
      RawText = "one two",
      Segments = [new() { Start = 0.5, End = 1, Text = "one" }, new() { Start = 1, End = 2, Text = "two" }],
    }, edited: false);

    var saved = transcripts.Get(id)!;
    Assert.Equal(["one", "two"], saved.Segments.Select(s => s.Text));
    Assert.Equal(0.5, saved.Segments[0].Start);

    saved.PreparedText = "One. Two.";
    transcripts.Save(saved, edited: true);
    Assert.Equal(2, transcripts.Get(id)!.Segments.Count);

    saved.RawText = "one too";
    transcripts.Save(saved, edited: true);
    Assert.Empty(transcripts.Get(id)!.Segments);
  }

  [Fact]
  public async Task RemoveRecord_RemovesTranscriptAndJob()
  {
    RequireDatabase();
    var id = await AddRecord("Song");
    new SqlTranscriptRepository(Context).Save(new Transcript { RecordId = id, RawText = "text" }, edited: false);
    new SqlAiRepository(Context).Enqueue([id], AiJobStep.Embed, force: false);

    await Records().RemoveRecord(id);

    using var context = Context();
    Assert.False(context.RecordTranscripts.Any());
    Assert.False(context.AiJobs.Any());
  }

  [Fact]
  public async Task Jobs_FilterByStateAndStep()
  {
    RequireDatabase();
    var waiting = await AddRecord("Waiting");
    var retrying = await AddRecord("Retrying");
    var failed = await AddRecord("Failed");
    var running = await AddRecord("Running");
    var ai = new SqlAiRepository(Context);
    ai.Enqueue([waiting, retrying, failed, running], AiJobStep.Transcribe, force: false);
    using (var context = Context())
    {
      context.AiJobs.Where(j => j.RecordId == retrying).ExecuteUpdate(s => s.SetProperty(j => j.Attempts, 1));
      context.AiJobs.Where(j => j.RecordId == failed).ExecuteUpdate(s => s.SetProperty(j => j.Failed, true).SetProperty(j => j.Attempts, 3));
      context.AiJobs.Where(j => j.RecordId == running).ExecuteUpdate(s => s.SetProperty(j => j.Step, (int)AiJobStep.Embed));
    }

    Guid[] Ids(AiJobFilter filter) => [.. ai.Jobs(filter, 0, 10).Items.Select(j => j.RecordId).Order()];

    Assert.Equal([waiting], Ids(new AiJobFilter { States = [AiJobState.Waiting], Running = [running] }));
    Assert.Equal([retrying], Ids(new AiJobFilter { States = [AiJobState.Retrying], Running = [running] }));
    Assert.Equal([failed], Ids(new AiJobFilter { States = [AiJobState.Failed], Running = [running] }));
    Assert.Equal([running], Ids(new AiJobFilter { States = [AiJobState.Running], Running = [running] }));
    Assert.Equal(new[] { waiting, failed }.Order(), Ids(new AiJobFilter { States = [AiJobState.Waiting, AiJobState.Failed], Running = [running] }));
    Assert.Equal([running], Ids(new AiJobFilter { Steps = [AiJobStep.Embed] }));
  }

  [Fact]
  public async Task EnqueueMissing_CreatesJobsOnlyForTranscribedGenresWithoutTranscript()
  {
    RequireDatabase();
    var songs = await AddGenre("Songs");
    var other = await AddGenre("Other");
    var ai = new SqlAiRepository(Context);
    Assert.True(ai.SaveGenreSetting(new AiGenreSetting { GenreId = songs, Transcribe = true, TemplateId = AiPrompts.SongId }));
    Assert.True(ai.SaveGenreSetting(new AiGenreSetting { GenreId = null, Transcribe = true }));
    var song = await AddRecord("Song", songs);
    var withoutGenre = await AddRecord("Unknown");
    await AddRecord("Other", other);
    var transcribed = await AddRecord("Transcribed", songs);
    new SqlTranscriptRepository(Context).Save(new Transcript { RecordId = transcribed, RawText = "text" }, edited: false);

    Assert.Equal(2, ai.EnqueueMissing());
    Assert.Equal(0, ai.EnqueueMissing());

    Assert.Equal(new[] { song, withoutGenre }.Order(), ai.Jobs(new AiJobFilter(), 0, 10).Items.Select(j => j.RecordId).Order());
    Assert.Equal([song], ai.Jobs(new AiJobFilter { Text = "SON" }, 0, 10).Items.Select(j => j.RecordId));
    var plan = ai.Plan(song)!;
    Assert.True(plan.Transcribe);
    Assert.Equal("Song", plan.Prompt!.Name);
    Assert.Null(ai.Plan(withoutGenre)!.Prompt);
  }

  [Fact]
  public async Task GenreSettings_KeepTheGenreWhenItsLastRecordIsRemoved()
  {
    RequireDatabase();
    var genre = await AddGenre("Songs");
    new SqlAiRepository(Context).SaveGenreSetting(new AiGenreSetting { GenreId = genre, Transcribe = true });

    await new SqlGenreRepository(Context).TryRemove("Songs");

    using var context = Context();
    Assert.True(context.Genres.Any(g => g.GenreId == genre));
  }

  [Fact]
  public async Task HasOpenJob_IgnoresFinallyFailedJobs()
  {
    RequireDatabase();
    var record = await AddRecord("250101-001");
    var ai = new SqlAiRepository(Context);
    Assert.False(ai.HasOpenJob(record));

    ai.Enqueue([record], AiJobStep.Transcribe, false);
    Assert.True(ai.HasOpenJob(record));

    ai.Update(new AiJob { RecordId = record, Failed = true });
    Assert.False(ai.HasOpenJob(record));
  }

  [Fact]
  public async Task TitleMode_IsStoredForTheGenre()
  {
    RequireDatabase();
    var genre = await AddGenre("Songs");
    var record = await AddRecord("250101-001", genre);
    var ai = new SqlAiRepository(Context);
    Assert.Equal(AiTitleMode.Content, ai.TitleMode("Songs"));

    ai.SaveGenreSetting(new AiGenreSetting { GenreId = genre, TitleMode = AiTitleMode.Beginning });

    Assert.Equal(AiTitleMode.Beginning, ai.TitleMode("Songs"));
    Assert.Equal(AiTitleMode.Beginning, ai.Plan(record)!.TitleMode);
    Assert.True(ai.Plan(record)!.Owned);
    Assert.Equal(AiTitleMode.Beginning, ai.GenreSettings().Single(s => s.GenreId == genre).TitleMode);
    Assert.Equal(AiTitleMode.Content, ai.TitleMode(null));
  }

  [Theory]
  [InlineData(true, false, true)]
  [InlineData(false, true, true)]
  [InlineData(false, false, false)]
  public async Task DeleteBitrate_KeepsAnEmptyGenreOnlyWhileItIsUsed(bool aiSetting, bool federationRule, bool kept)
  {
    RequireDatabase();
    var genre = await AddGenre("Songs");
    using (var setup = Context())
    {
      await setup.Genres.ExecuteUpdateAsync(setter => setter.SetProperty(g => g.Bitrate, 128), TestContext.Current.CancellationToken);
    }

    if (aiSetting)
    {
      new SqlAiRepository(Context).SaveGenreSetting(new AiGenreSetting { GenreId = genre, Transcribe = true });
    }

    if (federationRule)
    {
      await new SqlFederationRuleRepository(Context).Create(new Rule { Genres = [new Genre { GenreId = genre }] });
    }

    new SqlGenreRepository(Context).DeleteBitrate(genre);

    using var context = Context();
    Assert.Equal(kept, context.Genres.Any(g => g.GenreId == genre && g.Bitrate == null));
    Assert.Equal(aiSetting, context.AiGenreSettings.Any(s => s.GenreId == genre && s.Transcribe));
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task DeletedFederationRule_KeepsAnEmptyGenreOnlyWithAiSetting(bool aiSetting)
  {
    RequireDatabase();
    var genre = await AddGenre("Songs");
    if (aiSetting)
    {
      new SqlAiRepository(Context).SaveGenreSetting(new AiGenreSetting { GenreId = genre, Transcribe = true });
    }

    var rules = new SqlFederationRuleRepository(Context);
    var rule = await rules.Create(new Rule { Genres = [new Genre { GenreId = genre }] });

    await rules.Delete([rule.RuleId]);

    using var context = Context();
    Assert.Equal(aiSetting, context.Genres.Any(g => g.GenreId == genre));
    Assert.Equal(aiSetting, context.AiGenreSettings.Any(s => s.GenreId == genre && s.Transcribe));
  }

  [Fact]
  public async Task ChangedPrompts_PrepareTheTranscriptsOfTheGenreAgain()
  {
    RequireDatabase();
    var songs = await AddGenre("Songs");
    var other = await AddGenre("Other");
    var ai = new SqlAiRepository(Context);
    var transcripts = new SqlTranscriptRepository(Context);
    var song = await AddRecord("Song", songs);
    var edited = await AddRecord("Edited", songs);
    var otherSong = await AddRecord("Other", other);
    transcripts.Save(new Transcript { RecordId = song, RawText = "text" }, edited: false);
    transcripts.Save(new Transcript { RecordId = edited, RawText = "text" }, edited: true);
    transcripts.Save(new Transcript { RecordId = otherSong, RawText = "text" }, edited: false);
    var template = ai.SaveTemplate(new AiPromptTemplate { Name = "Lyrics", Prompt = "Format" })!;

    ai.SaveGenreSetting(new AiGenreSetting { GenreId = songs, Transcribe = true, TemplateId = template.TemplateId });
    var jobs = ai.Jobs(new AiJobFilter(), 0, 10).Items;
    Assert.Equal([song], jobs.Select(j => j.RecordId));
    Assert.Equal(AiJobStep.Prepare, jobs.Single().Step);

    ai.Remove(song);
    ai.SaveGenreSetting(new AiGenreSetting { GenreId = songs, Transcribe = true, TemplateId = template.TemplateId });
    Assert.Equal(0, ai.Jobs(new AiJobFilter(), 0, 10).TotalCount);

    ai.SaveTemplate(new AiPromptTemplate { TemplateId = template.TemplateId, Name = "Renamed", Prompt = "Format" });
    Assert.Equal(0, ai.Jobs(new AiJobFilter(), 0, 10).TotalCount);

    ai.SaveTemplate(new AiPromptTemplate { TemplateId = template.TemplateId, Name = "Renamed", Prompt = "Format better" });
    Assert.Equal([song], ai.Jobs(new AiJobFilter(), 0, 10).Items.Select(j => j.RecordId));

    ai.Remove(song);
    ai.DeleteTemplate(template.TemplateId);
    Assert.Equal([song], ai.Jobs(new AiJobFilter(), 0, 10).Items.Select(j => j.RecordId));
  }

  [Fact]
  public async Task NextDue_ReturnsJobsOfTheStepsWhichAreNotRunningAndWakesTheProcessing()
  {
    RequireDatabase();
    var notifier = new Mock<IAiJobNotifier>();
    var ai = new SqlAiRepository(Context, notifier.Object);
    var transcribe = await AddRecord("Transcribe");
    var prepare = await AddRecord("Prepare");
    var running = await AddRecord("Running");
    ai.Enqueue([transcribe, running], AiJobStep.Transcribe, false);
    ai.Enqueue([prepare], AiJobStep.Prepare, false);
    using (var context = Context())
    {
      // the job to prepare is due longer, so only the order by step returns the transcription first
      await context.AiJobs.Where(j => j.RecordId == prepare).ExecuteUpdateAsync(setter => setter.SetProperty(j => j.NextAttemptAt, DateTime.UtcNow.AddHours(-1)), TestContext.Current.CancellationToken);
    }

    var now = DateTime.UtcNow.AddSeconds(1);

    Assert.Equal(transcribe, ai.NextDue(now, AiJobStep.Transcribe, AiJobStep.Transcribe, [running])!.RecordId);
    Assert.Equal(prepare, ai.NextDue(now, AiJobStep.Prepare, AiJobStep.Embed, [])!.RecordId);
    Assert.Null(ai.NextDue(now, AiJobStep.Transcribe, AiJobStep.Transcribe, [transcribe, running]));
    Assert.Equal(transcribe, ai.NextDue(now, AiJobStep.Transcribe, AiJobStep.Embed, [running], byStep: true)!.RecordId);
    notifier.Verify(n => n.JobsChanged(), Times.Exactly(2));
  }

  [Fact]
  public async Task DeleteTemplate_RemovesItFromTheGenres()
  {
    RequireDatabase();
    var genre = await AddGenre("Speeches");
    var ai = new SqlAiRepository(Context);
    var template = ai.SaveTemplate(new AiPromptTemplate { Name = "Sermon", Prompt = "Summarise", Mode = AiPromptMode.Summarize })!;
    ai.SaveGenreSetting(new AiGenreSetting { GenreId = genre, Transcribe = true, TemplateId = template.TemplateId });

    Assert.True(ai.DeleteTemplate(template.TemplateId));

    Assert.Null(ai.GenreSettings().Single(s => s.GenreId == genre).TemplateId);
    Assert.False(ai.DeleteTemplate(AiPrompts.SongId));
    Assert.Null(ai.SaveTemplate(new AiPromptTemplate { TemplateId = AiPrompts.SongId, Name = "x", Prompt = "y" }));
  }

  [Fact]
  public async Task ReplaceFileNameTitle_ChangesOnlyTitlesFromTheFileNameOfThisInstance()
  {
    RequireDatabase();
    var fromFile = await AddRecord("250101-001", titleFromFileName: true);
    var tagged = await AddRecord("Tagged");
    var received = await AddRecord("250101-002", titleFromFileName: true, owner: "beta");
    var records = Records();

    Assert.True(records.ReplaceFileNameTitle(fromFile, "Amazing Grace"));
    Assert.False(records.ReplaceFileNameTitle(fromFile, "Again"));
    Assert.False(records.ReplaceFileNameTitle(tagged, "New"));
    Assert.False(records.ReplaceFileNameTitle(received, "New"));
    Assert.Equal("Amazing Grace", records.GetRecord(fromFile).Title);
  }

  [Fact]
  public void SaveMetaData_MarksTitlesTakenFromTheFileName()
  {
    RequireDatabase();
    var records = Records();

    records.SaveMetaData(new RecordMetaData { Title = " ", OriginalFileName = "250101-001", Checksum = "a", PhysicalFilePath = "/records/" }, []);
    records.SaveMetaData(new RecordMetaData { Title = "Song", OriginalFileName = "250101-002", Checksum = "b", PhysicalFilePath = "/records/" }, []);

    using var context = Context();
    var fromFile = context.Records.Single(r => r.Checksum == "a");
    Assert.Equal("250101-001", fromFile.Title);
    Assert.True(fromFile.TitleFromFileName);
    Assert.False(context.Records.Single(r => r.Checksum == "b").TitleFromFileName);
  }

  [Fact]
  public async Task VectorStore_FindsSimilarRecords()
  {
    RequireDatabase();
    var store = new PgVectorStore(Context, NullLogger<PgVectorStore>.Instance);
    await store.Ensure();
    Assert.SkipWhen(!store.IsAvailable, "The database offers no extension pgvector.");
    var grace = await AddRecord("Amazing Grace");
    var graceLive = await AddRecord("Grace live");
    var speech = await AddRecord("Speech");
    await store.Replace(grace, "m", [("a", [1f, 0f, 0f]), ("b", [0.9f, 0.1f, 0f])]);
    await store.Replace(graceLive, "m", [("a", [0.95f, 0.05f, 0f])]);
    await store.Replace(speech, "m", [("c", [0f, 0f, 1f])]);
    await store.Replace(speech, "other", [("c", [1f, 0f, 0f])]);

    Assert.Equal([grace, graceLive], await store.Search([1f, 0f, 0f], "m", 0.5, 10));
    Assert.Equal([graceLive], await store.Similar(grace, "m", 0.5, 10));

    await Records().RemoveRecord(graceLive);
    Assert.Empty(await store.Similar(grace, "m", 0.5, 10));

    var transcripts = new SqlTranscriptRepository(Context);
    foreach (var id in new[] { grace, speech })
    {
      transcripts.Save(new Transcript { RecordId = id, RawText = "text" }, edited: false);
    }

    Assert.Equal([speech], await store.Missing("m"));
    Assert.Equal([grace], await store.Missing("other"));
    new SqlAiRepository(Context).Enqueue([grace], AiJobStep.Transcribe, force: false);
    Assert.Empty(await store.Missing("other"));

    await store.Clear();
    Assert.Empty(await store.Search([1f, 0f, 0f], "m", 0.5, 10));
    Assert.Equal([speech], await store.Missing("m"));
  }
}
