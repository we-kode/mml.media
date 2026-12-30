namespace Media.API.Contracts.Livestreaming;

/// <summary>
/// Credentials, which encoders use to send to a livestream. They are only returned once, when they are created.
/// </summary>
/// <param name="Username">User name of encoders, which need one, e.g. for Icecast.</param>
/// <param name="Password">Password, stream key or bearer token.</param>
public record PushCredentialsResponse(string Username, string Password);
