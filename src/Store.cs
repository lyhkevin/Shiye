// SPDX-FileCopyrightText: 2026 lyhkevin
// SPDX-License-Identifier: GPL-3.0-only

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace Shiye
{
    [DataContract]
    public class Entry
    {
        [DataMember(IsRequired = true)] public string Id { get; set; }
        [DataMember(IsRequired = true)] public string Title { get; set; }
        [DataMember] public string Note { get; set; }
        [DataMember] public bool Done { get; set; }
        public DateTime? CompletedUtc { get; private set; }
        [DataMember(EmitDefaultValue = false)] public bool ImportedCompletion { get; private set; }
        [DataMember] public bool IsMail { get; set; }
        [DataMember(EmitDefaultValue = false)] public int Priority { get; set; }
        [DataMember(EmitDefaultValue = false)] public string TickTickDetails { get; set; }
        [DataMember(EmitDefaultValue = false)] public string[] TickTickAttachments { get; set; }

        [DataMember(Name = "CompletedUtc", EmitDefaultValue = false)]
        private string CompletedText
        {
            get { return CompletedUtc.HasValue ? CompletedUtc.Value.ToString("o", CultureInfo.InvariantCulture) : null; }
            set
            {
                if (value != null)
                    CompletedUtc = DateTime.ParseExact(value, "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            }
        }

        [OnDeserialized]
        void RestoreCompletion(StreamingContext context)
        {
            if (!Done || CompletedUtc.HasValue || String.IsNullOrEmpty(TickTickDetails)) return;
            const string prefix = "完成（北京时间）　";
            foreach (string line in TickTickDetails.Split('\n')) {
                DateTime time;
                if (line.StartsWith(prefix, StringComparison.Ordinal) &&
                    DateTime.TryParseExact(line.Substring(prefix.Length).Trim(), "yyyy-MM-dd HH:mm:ss",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out time)) {
                    CompletedUtc = Beijing.ToUtc(time);
                    ImportedCompletion = true;
                    break;
                }
            }
        }

        public void ToggleDone()
        {
            Done = !Done;
            CompletedUtc = Done ? (DateTime?)DateTime.UtcNow : null;
            ImportedCompletion = false;
        }

        private DateTime? reminderUtc;
        public DateTime? ReminderUtc
        {
            get { return reminderUtc; }
            set { reminderUtc = value.HasValue ? (DateTime?)Beijing.AsUtc(value.Value) : null; }
        }

        // Store the UTC instant in ISO format so fractional seconds survive a round trip.
        [DataMember(Name = "ReminderUtc", EmitDefaultValue = false)]
        private string ReminderText
        {
            get { return reminderUtc.HasValue ? reminderUtc.Value.ToString("o", CultureInfo.InvariantCulture) : null; }
            set
            {
                if (value == null) { reminderUtc = null; return; }
                ReminderUtc = DateTime.ParseExact(value, "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            }
        }

        public static Entry Create(string title)
        {
            return new Entry { Id = Guid.NewGuid().ToString("N"), Title = title, Note = "" };
        }
    }

    public enum AlertState { None, Scheduled, Today }

    public static class Beijing
    {
        private static readonly TimeSpan Offset = TimeSpan.FromHours(8);

        internal static DateTime AsUtc(DateTime instant)
        {
            return instant.Kind == DateTimeKind.Local ? instant.ToUniversalTime() : DateTime.SpecifyKind(instant, DateTimeKind.Utc);
        }

        public static DateTime Now { get { return FromUtc(DateTime.UtcNow); } }

        public static DateTime FromUtc(DateTime instant)
        {
            return new DateTimeOffset(AsUtc(instant)).ToOffset(Offset).DateTime;
        }

        public static DateTime ToUtc(DateTime beijingTime)
        {
            return new DateTimeOffset(DateTime.SpecifyKind(beijingTime, DateTimeKind.Unspecified), Offset).UtcDateTime;
        }

        public static AlertState State(Entry item, DateTime nowUtc)
        {
            if (item.Done || !item.ReminderUtc.HasValue) return AlertState.None;
            return FromUtc(item.ReminderUtc.Value).Date == FromUtc(nowUtc).Date ? AlertState.Today : AlertState.Scheduled;
        }
    }

    public class Store
    {
        private readonly string directory;
        private readonly string path;
        private readonly DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(List<Entry>));

        public static string DefaultDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ShiyeTasks"); }
        }

        public Store(string directory)
        {
            this.directory = directory;
            path = Path.Combine(directory, "tasks.json");
        }

        public List<Entry> Load()
        {
            string source = File.Exists(path) ? path : path + ".bak";
            if (!File.Exists(source)) return new List<Entry>();

            using (var file = File.OpenRead(source))
            {
                try
                {
                    var items = (List<Entry>)serializer.ReadObject(file);
                    if (items == null) throw new SerializationException();
                    var ids = new HashSet<string>(StringComparer.Ordinal);
                    foreach (Entry item in items)
                    {
                        if (item == null || String.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || item.Title == null)
                            throw new SerializationException();
                        if (item.Note == null) item.Note = "";
                    }
                    return items;
                }
                catch (Exception ex)
                {
                    throw new InvalidDataException("无法读取任务数据。原文件已保留在 " + source + "。", ex);
                }
            }
        }

        public void Save(List<Entry> items)
        {
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    serializer.WriteObject(file, items);
                    file.Flush(true);
                }
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak");
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }
}
