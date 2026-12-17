using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;

namespace Cms21GameplayPlus
{
    internal sealed class ProfileUserData<T> where T : class, new()
    {
        private readonly Dictionary<int, T> profiles = new Dictionary<int, T>();
        private readonly HashSet<int> dirty = new HashSet<int>();
        private readonly HashSet<int> unreadable = new HashSet<int>();
        private readonly DataContractJsonSerializer serializer =
            new DataContractJsonSerializer(typeof(T));

        private static string GetPath(int profile)
        {
            return Path.Combine(Path.GetDirectoryName(GlobalConfig.cfgProfile),
                "user data", "profile_" + profile + ".json");
        }

        internal T Current {
            get {
                int profile = GlobalState.LoadedProfileId;
                T data;
                if (profiles.TryGetValue(profile, out data))
                    return data;

                string path = GetPath(profile);
                data = new T();
                try {
                    if (File.Exists(path)) {
                        using (FileStream stream = File.OpenRead(path))
                            data = (T)serializer.ReadObject(stream);
                        if (data == null)
                            throw new InvalidDataException("Empty user data.");
                    }
                } catch (Exception exception) {
                    unreadable.Add(profile);
                    data = new T();
                    ModLogger.Log("[UserData] Read failed: " + path + Environment.NewLine +
                        exception, Types.LoggingLevels.Error);
                }
                profiles.Add(profile, data);
                return data;
            }
        }

        internal void MarkDirty()
        {
            dirty.Add(GlobalState.LoadedProfileId);
        }

        internal void Save()
        {
            if (dirty.Count == 0)
                return;

            foreach (int profile in new List<int>(dirty)) {
                if (unreadable.Contains(profile))
                    continue;
                string path = GetPath(profile);
                string temporary = path + ".tmp";
                try {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (FileStream stream = File.Create(temporary))
                        serializer.WriteObject(stream, profiles[profile]);
                    if (File.Exists(path))
                        File.Replace(temporary, path, null);
                    else
                        File.Move(temporary, path);
                    dirty.Remove(profile);
                } catch (Exception exception) {
                    ModLogger.Log("[UserData] Write failed: " + path + Environment.NewLine +
                        exception, Types.LoggingLevels.Error);
                }
            }
        }
    }
}
