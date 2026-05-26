using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using ClipboardHistory.Models;
using System.IO;

namespace ClipboardHistory.Services;

public class DatabaseService
{
    private readonly string _connectionString;

    public DatabaseService()
    {
        var dbFolder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ClipboardHistory");
        Directory.CreateDirectory(dbFolder);
        _connectionString = $"Data Source={Path.Combine(dbFolder, "clipboard.db")}";
        InitializeDatabase();
    }

    private void InitializeDatabase()
    {
        using var conn = NewConnection();
        var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS ClipboardItems (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ContentType TEXT NOT NULL,
                TextContent TEXT,
                ImagePath TEXT,
                Timestamp TEXT NOT NULL,
                IsPinned INTEGER NOT NULL DEFAULT 0,
                ContentHash TEXT NOT NULL DEFAULT ''
            );
            CREATE INDEX IF NOT EXISTS idx_timestamp ON ClipboardItems(Timestamp DESC);
            CREATE INDEX IF NOT EXISTS idx_pinned ON ClipboardItems(IsPinned DESC);
        ";
        cmd.ExecuteNonQuery();
    }

    private SqliteConnection NewConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }

    public void Insert(ClipboardItem item)
    {
        using var conn = NewConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO ClipboardItems (ContentType, TextContent, ImagePath, Timestamp, IsPinned, ContentHash)
            VALUES (@type, @text, @image, @time, @pin, @hash)";
        cmd.Parameters.AddWithValue("@type", item.ContentType);
        cmd.Parameters.AddWithValue("@text", (object?)item.TextContent ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@image", (object?)item.ImagePath ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@time", item.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff"));
        cmd.Parameters.AddWithValue("@pin", item.IsPinned ? 1 : 0);
        cmd.Parameters.AddWithValue("@hash", item.ContentHash);
        cmd.ExecuteNonQuery();
    }

    public List<ClipboardItem> GetAll()
    {
        var items = new List<ClipboardItem>();
        using var conn = NewConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM ClipboardItems ORDER BY IsPinned DESC, Timestamp DESC";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            items.Add(ReadItem(reader));
        return items;
    }

    public List<ClipboardItem> Search(string keyword)
    {
        var items = new List<ClipboardItem>();
        using var conn = NewConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM ClipboardItems WHERE ContentType = 'Text' AND TextContent LIKE @keyword ORDER BY IsPinned DESC, Timestamp DESC";
        cmd.Parameters.AddWithValue("@keyword", $"%{keyword}%");
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            items.Add(ReadItem(reader));
        return items;
    }

    public void TogglePin(long id)
    {
        using var conn = NewConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE ClipboardItems SET IsPinned = CASE WHEN IsPinned = 1 THEN 0 ELSE 1 END WHERE Id = @id";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public void Delete(long id)
    {
        using var conn = NewConnection();
        
        // 查图片路径
        string? imagePath = null;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT ImagePath FROM ClipboardItems WHERE Id = @id";
            cmd.Parameters.AddWithValue("@id", id);
            imagePath = cmd.ExecuteScalar() as string;
        }

        // 删记录（独立 command）
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "DELETE FROM ClipboardItems WHERE Id = @id";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }

        // 删图片文件
        if (!string.IsNullOrEmpty(imagePath) && File.Exists(imagePath))
        {
            try { File.Delete(imagePath); } catch { }
        }
    }

    public bool Exists(string contentHash)
    {
        if (string.IsNullOrEmpty(contentHash)) return false;
        using var conn = NewConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(1) FROM ClipboardItems WHERE ContentHash = @hash";
        cmd.Parameters.AddWithValue("@hash", contentHash);
        return (long)cmd.ExecuteScalar()! > 0;
    }

    /// <summary>按天数清理（每个操作独立 command，避免残留）</summary>
    public void CleanupByDays(int days)
    {
        var threshold = DateTime.Now.AddDays(-days).ToString("yyyy-MM-dd HH:mm:ss");
        var paths = new List<string>();

        using (var conn = NewConnection())
        {
            // 查询待删图片路径
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT ImagePath FROM ClipboardItems WHERE IsPinned = 0 AND Timestamp < @threshold";
                cmd.Parameters.AddWithValue("@threshold", threshold);
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    if (!reader.IsDBNull(0)) paths.Add(reader.GetString(0));
            }

            // 删除记录（独立 command）
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "DELETE FROM ClipboardItems WHERE IsPinned = 0 AND Timestamp < @threshold";
                cmd.Parameters.AddWithValue("@threshold", threshold);
                cmd.ExecuteNonQuery();
            }
        }

        // 删除图片文件
        foreach (var p in paths)
            if (File.Exists(p)) try { File.Delete(p); } catch { }
    }

    /// <summary>按条数清理（每个操作独立 command）</summary>
    public void CleanupByCount(int maxCount)
    {
        using (var conn = NewConnection())
        {
            // 统计置顶条数
            long pinnedCount;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT COUNT(1) FROM ClipboardItems WHERE IsPinned = 1";
                pinnedCount = (long)cmd.ExecuteScalar()!;
            }

            // 获取未置顶记录
            var toDelete = new List<(long Id, string? ImagePath)>();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "SELECT Id, ImagePath FROM ClipboardItems WHERE IsPinned = 0 ORDER BY Timestamp ASC";
                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                    toDelete.Add((reader.GetInt64(0), reader.IsDBNull(1) ? null : reader.GetString(1)));
            }

            var excess = toDelete.Count + pinnedCount - maxCount;
            if (excess <= 0) return;

            // 逐条删除（每条独立 command）
            for (int i = 0; i < excess && i < toDelete.Count; i++)
            {
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "DELETE FROM ClipboardItems WHERE Id = @id";
                    cmd.Parameters.AddWithValue("@id", toDelete[i].Id);
                    cmd.ExecuteNonQuery();
                }

                if (!string.IsNullOrEmpty(toDelete[i].ImagePath) && File.Exists(toDelete[i].ImagePath))
                    try { File.Delete(toDelete[i].ImagePath!); } catch { }
            }
        }
    }

    private static ClipboardItem ReadItem(SqliteDataReader reader)
    {
        return new ClipboardItem
        {
            Id = reader.GetInt64(0),
            ContentType = reader.GetString(1),
            TextContent = reader.IsDBNull(2) ? null : reader.GetString(2),
            ImagePath = reader.IsDBNull(3) ? null : reader.GetString(3),
            Timestamp = DateTime.Parse(reader.GetString(4)),
            IsPinned = reader.GetInt32(5) == 1,
            ContentHash = reader.IsDBNull(6) ? "" : reader.GetString(6)
        };
    }
}
