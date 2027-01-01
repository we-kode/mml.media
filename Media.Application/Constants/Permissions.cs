namespace Media.Application.Constants;

/// <summary>
/// Admin permissions checked by the media service. The values match the permission catalog of the identity service.
/// </summary>
public static class Permissions
{
  /// <summary>
  /// Permission value that grants every permission, including permissions added in later versions.
  /// </summary>
  public const string FullAccess = "*";

  /// <summary>
  /// Record permissions.
  /// </summary>
  public static class Records
  {
    public const string View = "records.view";
    public const string Upload = "records.upload";
    public const string Edit = "records.edit";
    public const string Delete = "records.delete";
    public const string AssignGroups = "records.assignGroups";
    public const string Lock = "records.lock";
    public const string Sync = "records.sync";
    public const string Backup = "records.backup";
  }

  /// <summary>
  /// Transcript permissions.
  /// </summary>
  public static class Transcripts
  {
    public const string View = "transcripts.view";
    public const string Edit = "transcripts.edit";
  }

  /// <summary>
  /// Permissions to manage genres.
  /// </summary>
  public static class Genres
  {
    public const string View = "genres.view";
    public const string Create = "genres.create";
    public const string Edit = "genres.edit";
    public const string Delete = "genres.delete";
  }

  /// <summary>
  /// Permissions to manage artists.
  /// </summary>
  public static class Artists
  {
    public const string View = "artists.view";
    public const string Create = "artists.create";
    public const string Edit = "artists.edit";
    public const string Delete = "artists.delete";
  }

  /// <summary>
  /// Permissions to manage albums.
  /// </summary>
  public static class Albums
  {
    public const string View = "albums.view";
    public const string Create = "albums.create";
    public const string Edit = "albums.edit";
    public const string Delete = "albums.delete";
  }

  /// <summary>
  /// Permissions to manage the cover library.
  /// </summary>
  public static class Covers
  {
    public const string View = "covers.view";
    public const string Create = "covers.create";
    public const string Edit = "covers.edit";
    public const string Delete = "covers.delete";
  }

  /// <summary>
  /// Share link permissions.
  /// </summary>
  public static class Share
  {
    public const string Create = "share.create";
  }

  /// <summary>
  /// Client permissions.
  /// </summary>
  public static class Clients
  {
    public const string Register = "clients.register";
  }

  /// <summary>
  /// Livestream permissions.
  /// </summary>
  public static class Livestreams
  {
    public const string View = "livestreams.view";
    public const string Create = "livestreams.create";
    public const string Edit = "livestreams.edit";
    public const string Delete = "livestreams.delete";
    public const string Control = "livestreams.control";
    public const string Credentials = "livestreams.credentials";
    public const string AssignGroups = "livestreams.assignGroups";
  }

  /// <summary>
  /// Announcement permissions.
  /// </summary>
  public static class Announcements
  {
    public const string View = "announcements.view";
    public const string Create = "announcements.create";
    public const string Edit = "announcements.edit";
    public const string Delete = "announcements.delete";
    public const string AssignGroups = "announcements.assignGroups";
  }

  /// <summary>
  /// Share rule permissions.
  /// </summary>
  public static class ShareRules
  {
    public const string View = "shareRules.view";
    public const string Create = "shareRules.create";
    public const string Edit = "shareRules.edit";
    public const string Delete = "shareRules.delete";
  }

  /// <summary>
  /// Statistics permissions.
  /// </summary>
  public static class Statistics
  {
    public const string View = "statistics.view";
  }

  /// <summary>
  /// Permissions for linked instances.
  /// </summary>
  public static class FederationPeers
  {
    public const string View = "federation.peers.view";
    public const string Register = "federation.peers.register";
    public const string Approve = "federation.peers.approve";
    public const string Unlink = "federation.peers.unlink";
    public const string Address = "federation.peers.address";
  }

  /// <summary>
  /// Permissions for federation invitations.
  /// </summary>
  public static class FederationInvitations
  {
    public const string View = "federation.invitations.view";
    public const string Create = "federation.invitations.create";
    public const string Delete = "federation.invitations.delete";
  }

  /// <summary>
  /// Permissions for federation rules.
  /// </summary>
  public static class FederationRules
  {
    public const string View = "federation.rules.view";
    public const string Create = "federation.rules.create";
    public const string Edit = "federation.rules.edit";
    public const string Delete = "federation.rules.delete";
  }

  /// <summary>
  /// Permissions for the federation audit log.
  /// </summary>
  public static class FederationAudit
  {
    public const string View = "federation.audit.view";
    public const string Delete = "federation.audit.delete";
  }

  /// <summary>
  /// Permissions for AI jobs.
  /// </summary>
  public static class AiJobs
  {
    public const string View = "ai.jobs.view";
    public const string Start = "ai.jobs.start";
    public const string Cancel = "ai.jobs.cancel";
    public const string Reprocess = "ai.jobs.reprocess";
  }

  /// <summary>
  /// Permissions for AI prompt templates.
  /// </summary>
  public static class AiTemplates
  {
    public const string View = "ai.templates.view";
    public const string Create = "ai.templates.create";
    public const string Edit = "ai.templates.edit";
    public const string Delete = "ai.templates.delete";
  }

  /// <summary>
  /// Permissions for AI genres.
  /// </summary>
  public static class AiGenres
  {
    public const string View = "ai.genres.view";
    public const string Edit = "ai.genres.edit";
  }

  /// <summary>
  /// Permissions to change global settings.
  /// </summary>
  public static class Settings
  {
    public const string Compression = "settings.compression";
    public const string UploadValidation = "settings.uploadValidation";
    public const string Share = "settings.share";
    public const string Ai = "settings.ai";
    public const string Federation = "settings.federation";
    public const string Storage = "settings.storage";
    public const string Statistics = "settings.statistics";
    public const string Backup = "settings.backup";
  }
}
