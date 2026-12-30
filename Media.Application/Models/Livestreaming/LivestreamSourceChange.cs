using Media.Application.Types.Livestreaming;

namespace Media.Application.Models.Livestreaming;

/// <summary>
/// Source of a livestream, which an admin requested to store or test.
/// </summary>
/// <param name="Type">The source type.</param>
/// <param name="Source">The settings of the source without credentials.</param>
/// <param name="Secret">The entered credentials, empty values keep the stored ones.</param>
/// <param name="Migrated">Whether the source was converted from the url of an older admin app.</param>
public record LivestreamSourceChange(LivestreamSourceType Type, LivestreamSource Source, LivestreamSecret Secret, bool Migrated);
