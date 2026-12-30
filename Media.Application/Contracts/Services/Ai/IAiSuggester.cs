using Media.Application.Models.Ai;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace Media.Application.Contracts.Services.Ai;

/// <summary>
/// Suggests values of the metadata of a record from its content. Nothing is stored.
/// </summary>
public interface IAiSuggester
{
  /// <summary>
  /// Returns the values, which can be suggested for the record, or null if the record does not exist.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="genre">Name of the genre, which determines how the title is created, or null without genre.</param>
  /// <param name="configuration">The current settings.</param>
  AiSuggestions? Available(Guid recordId, string? genre, AiConfiguration configuration);

  /// <summary>
  /// Returns whether an uploaded record without title gets a title created from its content.
  /// </summary>
  /// <param name="genre">Name of the genre or null without genre.</param>
  /// <param name="configuration">The current settings.</param>
  bool CreatesTitle(string? genre, AiConfiguration configuration);

  /// <summary>
  /// Returns a title for the record or null if its content is not recognisable.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="genre">Name of the genre, which determines how the title is created, or null without genre.</param>
  /// <param name="configuration">The current settings.</param>
  /// <param name="cancellationToken">Cancels the requests.</param>
  Task<string?> Title(Guid recordId, string? genre, AiConfiguration configuration, CancellationToken cancellationToken);

  /// <summary>
  /// Returns the names of the languages of the record separated by a slash or null if they are not recognisable.
  /// </summary>
  /// <param name="recordId">The record.</param>
  /// <param name="configuration">The current settings.</param>
  /// <param name="cancellationToken">Cancels the requests.</param>
  Task<string?> Language(Guid recordId, AiConfiguration configuration, CancellationToken cancellationToken);

  /// <summary>
  /// Creates a cover for the description with the image API. A configured chat model translates the description for it.
  /// </summary>
  /// <param name="description">What the cover should look like or stand for.</param>
  /// <param name="configuration">The current settings.</param>
  /// <param name="cancellationToken">Cancels the request.</param>
  /// <returns>The image as JPEG or PNG.</returns>
  Task<byte[]> Cover(string description, AiConfiguration configuration, CancellationToken cancellationToken);
}
