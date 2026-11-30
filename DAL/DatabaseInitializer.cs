using System;
using System.Data;
using System.Threading.Tasks;
using MySql.Data.MySqlClient;

namespace DAL
{
    /// <summary>
    /// מחלקה שאחראית להכין את בסיס הנתונים MuSeekDB לפני שהמערכת מתחילה לעבוד.
    /// נקראת בעליית השרת ויוצרת את הדיבי, הטבלאות ונתוני הפתיחה במידה ואינם קיימים.
    /// </summary>
    public static class DatabaseInitializer
    {
        private const string DatabaseName = "MuSeekDB";

        /// <summary>
        /// פעולת האתחול הראשית - נקראת מ-Program.cs בעת עליית האפליקציה
        /// </summary>
        public static async Task InitializeAsync(string serverConnectionString)
        {
            // שלב א': יצירת בסיס הנתונים אם אינו קיים
            await CreateDatabaseAsync(serverConnectionString);

            // מחרוזת חיבור מלאה הכוללת את שם בסיס הנתונים
            string dbConnectionString = $"{serverConnectionString}Database={DatabaseName};";

            // שלב ב': יצירת הטבלאות
            await CreateTablesAsync(dbConnectionString);

            // שלב ג': הכנסת נתוני ברירת מחדל לטבלאות
            await SeedRolesAsync(dbConnectionString);
            await SeedUsersAsync(dbConnectionString);

            // הודעת סיום האתחול
            Console.WriteLine("[DB] Initialization finished, the server is ready for requests");
        }

        /// <summary>
        /// יוצרת את בסיס הנתונים MuSeekDB במידה ואינו קיים.
        /// </summary>
        private static async Task CreateDatabaseAsync(string serverConnectionString)
        {
            using var connection = new MySqlConnection(serverConnectionString);
            Console.WriteLine("[DB] Connecting to the MySQL server...");
            await connection.OpenAsync();
            Console.WriteLine("[DB] Connected to the server");

            // בדיקה מוקדמת מול טבלת המערכת האם בסיס הנתונים כבר קיים
            string existsSql = "SELECT COUNT(*) FROM INFORMATION_SCHEMA.SCHEMATA WHERE SCHEMA_NAME = @Name;";
            using var existsCmd = new MySqlCommand(existsSql, connection);
            existsCmd.Parameters.AddWithValue("@Name", DatabaseName);
            long existing = Convert.ToInt64(await existsCmd.ExecuteScalarAsync());

            // יצירת בסיס הנתונים במידה ואינו קיים
            string sql = $"CREATE DATABASE IF NOT EXISTS `{DatabaseName}` CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;";
            using var command = new MySqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();

            if (existing > 0)
            {
                Console.WriteLine($"[DB] Database {DatabaseName} already exists");
            }
            else
            {
                Console.WriteLine($"[DB] Created new database: {DatabaseName}");
            }
        }

        /// <summary>
        /// יוצרת את 7 הטבלאות של MuSeek כולל שדה IsActive ומפתחות זרים.
        /// </summary>
        private static async Task CreateTablesAsync(string dbConnectionString)
        {
            string createTablesSql = @"
                -- 1. טבלת תפקידים
                CREATE TABLE IF NOT EXISTS Roles (
                    RoleId INT AUTO_INCREMENT PRIMARY KEY,
                    RoleName VARCHAR(50) NOT NULL UNIQUE
                ) ENGINE=InnoDB;

                -- 2. טבלת משתמשים (כוללת מחיקה רכה - IsActive)
                CREATE TABLE IF NOT EXISTS Users (
                    UserId INT AUTO_INCREMENT PRIMARY KEY,
                    Username VARCHAR(50) NOT NULL UNIQUE,
                    Email VARCHAR(100) NOT NULL UNIQUE,
                    PasswordHash VARCHAR(255) NOT NULL,
                    RoleId INT NOT NULL,
                    IsActive BOOLEAN NOT NULL DEFAULT TRUE,
                    CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (RoleId) REFERENCES Roles(RoleId) ON DELETE RESTRICT ON UPDATE CASCADE
                ) ENGINE=InnoDB;

                -- 3. טבלת ז'אנרים
                CREATE TABLE IF NOT EXISTS Genres (
                    GenreId INT AUTO_INCREMENT PRIMARY KEY,
                    GenreName VARCHAR(50) NOT NULL UNIQUE
                ) ENGINE=InnoDB;

                -- 4. טבלת שירים
                CREATE TABLE IF NOT EXISTS Songs (
                    SongId INT AUTO_INCREMENT PRIMARY KEY,
                    Title VARCHAR(100) NOT NULL,
                    Artist VARCHAR(100) NOT NULL,
                    GenreId INT NOT NULL,
                    DurationSeconds INT,
                    FOREIGN KEY (GenreId) REFERENCES Genres(GenreId) ON DELETE RESTRICT ON UPDATE CASCADE
                ) ENGINE=InnoDB;

                -- 5. טבלת פלייליסטים (אישיים וקהילתיים)
                CREATE TABLE IF NOT EXISTS Playlists (
                    PlaylistId INT AUTO_INCREMENT PRIMARY KEY,
                    Title VARCHAR(100) NOT NULL,
                    UserId INT NOT NULL,
                    IsCommunity BOOLEAN DEFAULT FALSE,
                    CreatedAt DATETIME DEFAULT CURRENT_TIMESTAMP,
                    FOREIGN KEY (UserId) REFERENCES Users(UserId) ON DELETE RESTRICT ON UPDATE CASCADE
                ) ENGINE=InnoDB;

                -- 6. טבלת איחוד: שירים בפלייליסט והצבעות
                CREATE TABLE IF NOT EXISTS PlaylistSongs (
                    PlaylistId INT NOT NULL,
                    SongId INT NOT NULL,
                    AddedByUserId INT NOT NULL,
                    VotesCount INT DEFAULT 0,
                    PRIMARY KEY (PlaylistId, SongId),
                    FOREIGN KEY (PlaylistId) REFERENCES Playlists(PlaylistId) ON DELETE CASCADE ON UPDATE CASCADE,
                    FOREIGN KEY (SongId) REFERENCES Songs(SongId) ON DELETE CASCADE ON UPDATE CASCADE,
                    FOREIGN KEY (AddedByUserId) REFERENCES Users(UserId) ON DELETE RESTRICT ON UPDATE CASCADE
                ) ENGINE=InnoDB;

                -- 7. טבלת איחוד: דירוגים ומועדפים
                CREATE TABLE IF NOT EXISTS SongRatings (
                    UserId INT NOT NULL,
                    SongId INT NOT NULL,
                    Rating INT CHECK (Rating BETWEEN 1 AND 5),
                    IsFavorite BOOLEAN DEFAULT FALSE,
                    PRIMARY KEY (UserId, SongId),
                    FOREIGN KEY (UserId) REFERENCES Users(UserId) ON DELETE CASCADE ON UPDATE CASCADE,
                    FOREIGN KEY (SongId) REFERENCES Songs(SongId) ON DELETE CASCADE ON UPDATE CASCADE
                ) ENGINE=InnoDB;
            ";

            using var connection = new MySqlConnection(dbConnectionString);
            await connection.OpenAsync();
            using var command = new MySqlCommand(createTablesSql, connection);
            await command.ExecuteNonQueryAsync();

            Console.WriteLine("[DB] All seven tables are ready");
        }

        /// <summary>
        /// הכנסת תפקידי הליבה של המערכת במידה והטבלה ריקה.
        /// </summary>
        private static async Task SeedRolesAsync(string dbConnectionString)
        {
            using var connection = new MySqlConnection(dbConnectionString);
            await connection.OpenAsync();

            string checkSql = "SELECT COUNT(*) FROM Roles;";
            using var checkCmd = new MySqlCommand(checkSql, connection);
            long count = Convert.ToInt64(await checkCmd.ExecuteScalarAsync());

            if (count == 0)
            {
                string insertSql = @"
                    INSERT INTO Roles (RoleId, RoleName) VALUES 
                    (4, 'SuperAdmin'),
                    (3, 'Host'),
                    (2, 'User'),
                    (1, 'Guest');
                ";
                using var insertCmd = new MySqlCommand(insertSql, connection);
                await insertCmd.ExecuteNonQueryAsync();

                Console.WriteLine("[DB] Added the four roles: SuperAdmin, Host, User, Guest");
            }
            else
            {
                Console.WriteLine("[DB] Roles table already filled");
            }
        }

        /// <summary>
        /// הכנסת 5 משתמשים ראשוניים לצורכי בדיקות עם סיסמאות מגובבות
        /// </summary>
        private static async Task SeedUsersAsync(string dbConnectionString)
        {
            using var connection = new MySqlConnection(dbConnectionString);
            await connection.OpenAsync();

            string checkSql = "SELECT COUNT(*) FROM Users;";
            using var checkCmd = new MySqlCommand(checkSql, connection);
            long count = Convert.ToInt64(await checkCmd.ExecuteScalarAsync());

            if (count == 0)
            {
                // רשימת המשתמשים ההתחלתיים (שם משתמש, אימייל, מזהה תפקיד)
                var initialUsers = new[]
                {
                    ("admin", "admin@museek.com", 4),
                    ("host", "host@museek.com", 3),
                    ("host_shira", "shira@museek.com", 3),
                    ("david", "david@museek.com", 2),
                    ("shaked", "shaked@museek.com", 2),
                };

                string insertSql = @"
                    INSERT INTO Users (Username, Email, PasswordHash, RoleId, IsActive) 
                    VALUES (@Username, @Email, @Hash, @RoleId, TRUE);";

                foreach (var (username, email, roleId) in initialUsers)
                {
                    // יצירת גיבוב ו-Salt אקראי חדשים בכל איטרציה של הלולאה
                    string uniqueHash = BCrypt.Net.BCrypt.HashPassword("123456");

                    using var insertCmd = new MySqlCommand(insertSql, connection);
                    insertCmd.Parameters.AddWithValue("@Username", username);
                    insertCmd.Parameters.AddWithValue("@Email", email);
                    insertCmd.Parameters.AddWithValue("@Hash", uniqueHash);
                    insertCmd.Parameters.AddWithValue("@RoleId", roleId);

                    await insertCmd.ExecuteNonQueryAsync();
                }

                Console.WriteLine("[DB] Seed users added");
            }
            else
            {
                Console.WriteLine($"[DB] Users table already has {count} users, no seed users added");
            }
        }
    }
}