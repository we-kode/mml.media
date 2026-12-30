using Media.API.Contracts.Ai;
using Media.Application.Contracts.Services.Ai;
using Media.Application.Models.Ai;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.API.Services.Ai;

/// <summary>
/// Creates suggestions of the AI with the stored settings. Nothing is stored. Errors of the APIs are part of the answers.
/// </summary>
public class AiSuggestionService(AiSettingsService settings, IAiSuggester suggester)
{
  // time after which a suggestion is given up
  private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

  /// <summary>
  /// Whether covers can be created from a description.
  /// </summary>
  public bool CanDesignCovers => settings.Status().CoverDesign;

  /// <summary>
  /// Returns which values can be suggested for a record or null, if the record does not exist.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="genre">Name of the genre, which determines how the title is created, or null without genre.</param>
  public AiSuggestions? Available(Guid recordId, string? genre) => suggester.Available(recordId, genre, settings.Current());

  /// <summary>
  /// Suggests a title for a record from its content.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="genre">Name of the genre, which determines how the title is created, or null without genre.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  public Task<AiSuggestionResponse> Title(Guid recordId, string? genre, CancellationToken cancellationToken) =>
    Suggest((configuration, token) => suggester.Title(recordId, genre, configuration, token), cancellationToken);

  /// <summary>
  /// Detects the languages of a record from its content.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  public Task<AiSuggestionResponse> Language(Guid recordId, CancellationToken cancellationToken) =>
    Suggest((configuration, token) => suggester.Language(recordId, configuration, token), cancellationToken);

  /// <summary>
  /// Creates a cover from a description.
  /// </summary>
  /// <param name="description">The description.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  public async Task<AiCoverResponse> Cover(string description, CancellationToken cancellationToken)
  {
    var (image, error) = await Request((configuration, token) => suggester.Cover(description, configuration, token), cancellationToken).ConfigureAwait(false);
    return new AiCoverResponse { Success = error == null, Image = image, Message = error };
  }

  private async Task<AiSuggestionResponse> Suggest(Func<AiConfiguration, CancellationToken, Task<string?>> suggest, CancellationToken cancellationToken)
  {
    var (value, error) = await Request(suggest, cancellationToken).ConfigureAwait(false);
    return new AiSuggestionResponse { Success = error == null, Value = value, Message = error };
  }

  private async Task<(T? Value, string? Error)> Request<T>(Func<AiConfiguration, CancellationToken, Task<T>> request, CancellationToken cancellationToken)
  {
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    timeout.CancelAfter(Timeout);
    try
    {
      return (await request(settings.Current(), timeout.Token).ConfigureAwait(false), null);
    }
    catch (Exception e) when (AiSettingsService.IsRequestError(e) && !cancellationToken.IsCancellationRequested)
    {
      return (default, AiSettingsService.ErrorMessage(e));
    }
  }
}
