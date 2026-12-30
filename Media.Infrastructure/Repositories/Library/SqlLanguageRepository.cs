using Media.Application.Contracts.Repositories.Library;
using Media.Application.Extensions;
using Media.Application.Models.ClientAccess;
using Media.Application.Models.Library;
using Media.Application.Models.Recordings;
using Media.DBContext;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Media.Infrastructure.Repositories.Library;

public class SqlLanguageRepository(Func<ApplicationDBContext> contextFactory) : ILanguageRepository
{
  public Languages ListLanguages(string? filter, bool filterByGroups, IEnumerable<Guid> clientGroups, int skip = 0, int take = 100)
  {
    using var context = contextFactory();
    var rows = context.Languages
      .Where(lang => !filterByGroups || lang.Records.Any(rec => rec.Groups.Any(g => clientGroups.Contains(g.GroupId))))
      .Select(lang => lang.Name)
      .ToList();
    var visible = rows.SelectMany(codes => codes.SplitLanguages()).ToHashSet();
    var langs = context.Languages
      .Where(lang => visible.Contains(lang.Name))
      .AsEnumerable()
      .Where(lang => string.IsNullOrEmpty(filter) || lang.Name.LanguageMatches(filter))
      .Select(lang => new Language { LanguageId = lang.LanguageId, Name = lang.Name.ToLanguageNames() })
      .OrderBy(lang => lang.Name, StringComparer.InvariantCultureIgnoreCase)
      .ToList();

    return new Languages
    {
      TotalCount = langs.Count,
      Items = [.. langs.Skip(skip).Take(take)]
    };
  }

  public async Task TryRemove(string? languageName)
  {
    if (languageName.ToLanguageCodes() is not { } codes)
    {
      return;
    }

    using var context = contextFactory();
    var candidates = codes.SplitLanguages().Append(codes).ToList();
    var used = await context.Languages
      .Where(lang => lang.Records.Any())
      .Select(lang => lang.Name)
      .ToListAsync().ConfigureAwait(false);
    var kept = used.Concat(used.SelectMany(name => name.SplitLanguages())).ToHashSet();
    var removed = candidates.Where(name => !kept.Contains(name)).ToList();
    context.Languages.RemoveRange(context.Languages.Where(lang => removed.Contains(lang.Name)));
    await context.SaveChangesAsync().ConfigureAwait(false);
  }

  public async Task<Language?> TryGetOrCreate(string? languageName)
  {
    if (languageName.ToLanguageCodes() is not { } codes)
    {
      return null;
    }

    using var context = contextFactory();
    // the single languages of a combination are created too, so they can be filtered
    var names = codes.SplitLanguages().Append(codes).Distinct().ToList();
    var rows = await context.Languages.Where(lang => names.Contains(lang.Name)).ToListAsync().ConfigureAwait(false);
    foreach (var name in names.Where(name => rows.All(row => row.Name != name)).ToList())
    {
      var row = new DBContext.Models.Language { Name = name };
      context.Languages.Add(row);
      rows.Add(row);
    }

    await context.SaveChangesAsync().ConfigureAwait(false);
    var language = rows.First(row => row.Name == codes);
    return new Language { LanguageId = language.LanguageId, Name = language.Name.ToLanguageNames() };
  }
}
