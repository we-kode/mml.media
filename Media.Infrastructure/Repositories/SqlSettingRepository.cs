using Media.Application.Contracts.Repositories;
using Media.Application.Models;
using Media.DBContext;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace Media.Infrastructure.Repositories;

public class SqlSettingsRepository(Func<ApplicationDBContext> contextFactory) : ISettingRepository
{
  private readonly Func<ApplicationDBContext> _contextFactory = contextFactory;

  public string Get(string key, string defaultValue)
  {
    using var context = _contextFactory();
    return context.Settings.FirstOrDefault(s => s.Key == key)?.Value ?? defaultValue;
  }

  public IDictionary<string, string> GetByPrefix(string prefix)
  {
    using var context = _contextFactory();
    return context.Settings.Where(s => s.Key.StartsWith(prefix)).ToDictionary(s => s.Key, s => s.Value);
  }

  public Settings Get()
  {
    using var context = _contextFactory();
    var dbSettings = context.Settings.ToDictionary(s => s.Key, s => s.Value);
    var settings = new Settings();
    foreach (var key in dbSettings.Keys)
    {
      Type type = typeof(Settings);
      // Get the PropertyInfo object by passing the property name.
      var propInfo = type.GetProperty(key);
      if (propInfo == null)
      {
        continue;
      }
      var converter = TypeDescriptor.GetConverter(propInfo.PropertyType);
      propInfo.SetValue(settings, converter.ConvertFromString(dbSettings[key]), null);
    }

    return settings;
  }

  public void Save(string key, string value)
  {
    using var context = _contextFactory();
    var settings = context.Settings.FirstOrDefault(s => s.Key == key);
    if (settings == null)
    {
      settings = new DBContext.Models.Setting
      {
        Key = key,
        Value = value
      };
      context.Settings.Add(settings);
    }

    settings.Value = value;
    context.SaveChanges();
  }

  public void Save(Settings settings)
  {
    using var context = _contextFactory();
    var dict = settings.ToDictionary();
    foreach (var key in dict.Keys)
    {
      var dbSettings = context.Settings.FirstOrDefault(s => s.Key == key);
      if (dbSettings == null)
      {
        dbSettings = new DBContext.Models.Setting
        {
          Key = key
        };
        context.Add(dbSettings);
      }

      dbSettings.Value = dict[key];
    }

    context.SaveChanges();
  }
}
