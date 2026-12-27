using System;
using System.IO;
using System.Text.Json;
using Serilog;

namespace VoiceInput.Utils;

public class AppConfig
{
    public string? AppId { get; set; }
    public string? ApiSecret { get; set; }
    public string? ApiKey { get; set; }
}

public static class ConfigManager
{
    public static AppConfig LoadConfig()
    {
        var configDirPath = AppPaths.ConfigDirectory;
        var configFilePath = AppPaths.ConfigFilePath;

        try
        {
            Directory.CreateDirectory(configDirPath);

            if (!File.Exists(configFilePath))
            {
                var defaultConfig = new AppConfig();
                var defaultJson = JsonSerializer.Serialize(defaultConfig, AppConfigJsonContext.Default.AppConfig);

                File.WriteAllText(configFilePath, defaultJson);
                return defaultConfig;
            }

            var configJson = File.ReadAllText(configFilePath);
            return JsonSerializer.Deserialize(configJson, AppConfigJsonContext.Default.AppConfig) ?? new AppConfig();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "配置文件读取失败，将使用空配置：{ConfigPath}", configFilePath);
            return new AppConfig();
        }
    }

    public static bool SaveConfig(AppConfig config)
    {
        var configDirPath = AppPaths.ConfigDirectory;
        var configFilePath = AppPaths.ConfigFilePath;

        try
        {
            Directory.CreateDirectory(configDirPath);
            var json = JsonSerializer.Serialize(config, AppConfigJsonContext.Default.AppConfig);
            File.WriteAllText(configFilePath, json);
            Log.Information("配置文件已保存：{ConfigPath}", configFilePath);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "配置文件保存失败：{ConfigPath}", configFilePath);
            return false;
        }
    }
}
