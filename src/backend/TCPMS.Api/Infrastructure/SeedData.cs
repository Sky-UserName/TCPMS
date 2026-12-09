using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using TCPMS.Api.Contracts;
using TCPMS.Api.Domain;

namespace TCPMS.Api.Infrastructure;

/// <summary>
/// 初始化基础数据。
/// 原则：地区、角色、菜单、字典、订阅消息模板属于配置，必须存在；
/// 门店 / 房型 / 订单 / 用户等业务数据只在空库且 Seed:DemoData 显式为 true 时写入少量样例。
/// 默认关：生产环境忘记配置时不会把演示门店、房型和订单灌进真实库。
/// </summary>
public static class SeedData
{
    // 初始管理员口令优先从配置读取，避免把固定口令写死在代码里。
    private const string DefaultAdminPassword = "Admin@123456";

    private static readonly Guid ShanghaiStoreId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid HangzhouStoreId = Guid.Parse("00000000-0000-0000-0000-000000000002");

    private static readonly Guid StandardRoomId = Guid.Parse("00000000-0000-0000-0000-000000000011");
    private static readonly Guid BedRoomId = Guid.Parse("00000000-0000-0000-0000-000000000012");
    private static readonly Guid LakeViewRoomId = Guid.Parse("00000000-0000-0000-0000-000000000021");
    private static readonly Guid PendingRoomId = Guid.Parse("00000000-0000-0000-0000-000000000022");

    private static readonly Guid DemoUserId = Guid.Parse("00000000-0000-0000-0000-000000000301");

    public static async Task InitializeAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var configuration = scope.ServiceProvider.GetService<IConfiguration>();
        var passwordHasher = new PasswordHasher<AdminUser>();

        await db.Database.EnsureCreatedAsync();
        await EnsureBookingOrderColumnsAsync(db);
        await EnsureAdminUserColumnsAsync(db);
        await EnsureWxUserColumnsAsync(db);
        await EnsureWithdrawalColumnsAsync(db);
        await EnsureMallTablesAsync(db);
        await EnsureCommunityTablesAsync(db);
        await SeedRegionsAsync(db);

        var roles = await SeedRolesAsync(db);
        await SeedAdminAsync(db, configuration, passwordHasher, roles);
        await SeedConfigurationAsync(db);
        await EnsureMallSeedAsync(db);
        await EnsureCommunitySeedAsync(db);
        await db.SaveChangesAsync();
        // 老库里的占位品牌与已下线的「要点卡片」模块在这里一次性清理。
        await NormalizeLegacyContentAsync(db);

        var seedDemoData = configuration?.GetValue<bool?>("Seed:DemoData") ?? false;
        if (seedDemoData && !await db.Stores.AnyAsync())
        {
            await SeedDemoBusinessAsync(db, passwordHasher, roles);
            await db.SaveChangesAsync();
        }
    }

    // EnsureCreated does not alter an existing MySQL schema. Keep the small set of
    // order fields added after the first release compatible with existing databases.
    private static async Task EnsureBookingOrderColumnsAsync(AppDbContext db)
    {
        if (!db.Database.IsRelational())
        {
            return;
        }

        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync();
        }

        try
        {
            var columns = new[]
            {
                (Name: "VerificationStatus", Definition: "varchar(32) NOT NULL DEFAULT 'Unverified'"),
                (Name: "VerifiedAt", Definition: "datetime(6) NULL"),
                (Name: "Note", Definition: "longtext NULL"),
                (Name: "VerificationCode", Definition: "varchar(64) NULL"),
                (Name: "WxUserNickname", Definition: "varchar(255) NULL")
            };
            foreach (var column in columns)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS " +
                                      "WHERE LOWER(TABLE_SCHEMA) = LOWER(DATABASE()) " +
                                      "AND LOWER(TABLE_NAME) = LOWER('BookingOrders') " +
                                      "AND LOWER(COLUMN_NAME) = LOWER(@columnName)";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@columnName";
                parameter.Value = column.Name;
                command.Parameters.Add(parameter);
                var exists = Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
                if (!exists)
                {
                    await using var alterCommand = connection.CreateCommand();
                    alterCommand.CommandText = $"ALTER TABLE `BookingOrders` ADD COLUMN `{column.Name}` {column.Definition}";
                    await alterCommand.ExecuteNonQueryAsync();
                }
            }
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }

        var paidOrders = await db.BookingOrders
            .Where(x => x.PaymentStatus == "Paid")
            .ToListAsync();
        var nicknameRows = await (
            from user in db.WxUsers.AsNoTracking()
            join order in db.BookingOrders.AsNoTracking()
                on user.Id equals order.WxUserId
            where order.PaymentStatus == "Paid" && order.WxUserNickname == null
            select new { user.Id, user.Nickname })
            .Distinct()
            .ToListAsync();
        var nicknames = nicknameRows
            .GroupBy(x => x.Id)
            .ToDictionary(x => x.Key, x => x.First().Nickname);
        var changed = false;
        foreach (var order in paidOrders)
        {
            if (order.Status is OrderStatuses.PaidPendingConfirmation or OrderStatuses.ConfirmedPendingCheckIn)
            {
                order.Status = OrderStatuses.PaidPendingVerification;
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(order.VerificationCode) &&
                order.Status == OrderStatuses.PaidPendingVerification)
            {
                order.VerificationCode = Guid.NewGuid().ToString("N");
                changed = true;
            }
            if (string.IsNullOrWhiteSpace(order.WxUserNickname) && nicknames.TryGetValue(order.WxUserId, out var nickname))
            {
                order.WxUserNickname = nickname;
                changed = true;
            }
        }
        if (changed)
        {
            await db.SaveChangesAsync();
        }
    }

    // 门店员工改为从「会员管理」选人后，AdminUsers 需要记录关联的微信会员。
    // 老库没有这一列，启动时按需补齐，避免手工改表。
    private static async Task EnsureAdminUserColumnsAsync(AppDbContext db)
    {
        if (!db.Database.IsRelational())
        {
            return;
        }

        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using var checkCommand = connection.CreateCommand();
            checkCommand.CommandText = "SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS " +
                                       "WHERE LOWER(TABLE_SCHEMA) = LOWER(DATABASE()) " +
                                       "AND LOWER(TABLE_NAME) = LOWER('AdminUsers') " +
                                       "AND LOWER(COLUMN_NAME) = LOWER('WxUserId')";
            var exists = Convert.ToInt32(await checkCommand.ExecuteScalarAsync()) > 0;
            if (!exists)
            {
                await using var alterCommand = connection.CreateCommand();
                alterCommand.CommandText = "ALTER TABLE `AdminUsers` ADD COLUMN `WxUserId` char(36) NULL";
                await alterCommand.ExecuteNonQueryAsync();
            }
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    // 一个微信账号可以申请多家民宿，商家端需要记住「当前正在管理哪一家」。
    // 老库没有 CurrentStoreId，启动时按需补齐，避免手工改表。
    private static async Task EnsureWxUserColumnsAsync(AppDbContext db)
    {
        if (!db.Database.IsRelational())
        {
            return;
        }

        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere)
        {
            await connection.OpenAsync();
        }

        try
        {
            await using var checkCommand = connection.CreateCommand();
            checkCommand.CommandText = "SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS " +
                                       "WHERE LOWER(TABLE_SCHEMA) = LOWER(DATABASE()) " +
                                       "AND LOWER(TABLE_NAME) = LOWER('WxUsers') " +
                                       "AND LOWER(COLUMN_NAME) = LOWER('CurrentStoreId')";
            var exists = Convert.ToInt32(await checkCommand.ExecuteScalarAsync()) > 0;
            if (!exists)
            {
                await using var alterCommand = connection.CreateCommand();
                alterCommand.CommandText = "ALTER TABLE `WxUsers` ADD COLUMN `CurrentStoreId` char(36) NULL";
                await alterCommand.ExecuteNonQueryAsync();
            }
        }
        finally
        {
            if (openedHere)
            {
                await connection.CloseAsync();
            }
        }
    }

    /// <summary>
    /// 商城是后加模块，EnsureCreated 只在空库时建表，老库不会自动补表。
    /// 这里按模型定义显式建一遍（IF NOT EXISTS），保证已有数据库升级后立即可用。
    /// </summary>
    private static async Task EnsureMallTablesAsync(AppDbContext db)
    {
        if (!db.Database.IsRelational())
        {
            return;
        }

        var statements = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS `ProductCategories` (
              `Id` char(36) NOT NULL,
              `Name` varchar(64) NOT NULL,
              `SortOrder` int NOT NULL DEFAULT 0,
              `IsEnabled` tinyint(1) NOT NULL DEFAULT 1,
              `CreatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`Id`)
            ) CHARACTER SET=utf8mb4
            """,
            """
            CREATE TABLE IF NOT EXISTS `Products` (
              `Id` char(36) NOT NULL,
              `CategoryId` char(36) NOT NULL,
              `Name` varchar(120) NOT NULL,
              `Subtitle` varchar(200) NULL,
              `CoverImageUrl` varchar(512) NULL,
              `ImagesJson` longtext NULL,
              `DetailHtml` longtext NULL,
              `PriceCents` int NOT NULL DEFAULT 0,
              `OriginalPriceCents` int NULL,
              `Stock` int NOT NULL DEFAULT 0,
              `SalesCount` int NOT NULL DEFAULT 0,
              `Status` varchar(32) NOT NULL DEFAULT 'Draft',
              `SortOrder` int NOT NULL DEFAULT 0,
              `CreatedAt` datetime(6) NOT NULL,
              `UpdatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`Id`),
              KEY `IX_Products_CategoryId_Status` (`CategoryId`,`Status`)
            ) CHARACTER SET=utf8mb4
            """,
            """
            CREATE TABLE IF NOT EXISTS `ProductSkus` (
              `Id` char(36) NOT NULL,
              `ProductId` char(36) NOT NULL,
              `Name` varchar(120) NOT NULL,
              `PriceCents` int NOT NULL DEFAULT 0,
              `OriginalPriceCents` int NULL,
              `Stock` int NOT NULL DEFAULT 0,
              `SalesCount` int NOT NULL DEFAULT 0,
              `SortOrder` int NOT NULL DEFAULT 0,
              `IsEnabled` tinyint(1) NOT NULL DEFAULT 1,
              PRIMARY KEY (`Id`),
              KEY `IX_ProductSkus_ProductId` (`ProductId`),
              CONSTRAINT `FK_ProductSkus_Products_ProductId` FOREIGN KEY (`ProductId`) REFERENCES `Products` (`Id`) ON DELETE CASCADE
            ) CHARACTER SET=utf8mb4
            """,
            """
            CREATE TABLE IF NOT EXISTS `UserAddresses` (
              `Id` char(36) NOT NULL,
              `WxUserId` char(36) NOT NULL,
              `ReceiverName` varchar(64) NOT NULL,
              `Phone` varchar(32) NOT NULL,
              `Province` varchar(64) NOT NULL,
              `City` varchar(64) NOT NULL,
              `District` varchar(64) NOT NULL,
              `Detail` varchar(256) NOT NULL,
              `IsDefault` tinyint(1) NOT NULL DEFAULT 0,
              `CreatedAt` datetime(6) NOT NULL,
              `UpdatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`Id`),
              KEY `IX_UserAddresses_WxUserId` (`WxUserId`)
            ) CHARACTER SET=utf8mb4
            """,
            """
            CREATE TABLE IF NOT EXISTS `MallOrders` (
              `Id` char(36) NOT NULL,
              `OrderNumber` varchar(64) NOT NULL,
              `WxUserId` char(36) NOT NULL,
              `Status` varchar(32) NOT NULL DEFAULT 'PendingPayment',
              `PaymentStatus` varchar(32) NOT NULL DEFAULT 'Unpaid',
              `ProductAmountCents` int NOT NULL DEFAULT 0,
              `FreightCents` int NOT NULL DEFAULT 0,
              `TotalAmountCents` int NOT NULL DEFAULT 0,
              `ItemCount` int NOT NULL DEFAULT 0,
              `ReceiverName` varchar(64) NOT NULL,
              `ReceiverPhone` varchar(32) NOT NULL,
              `Province` varchar(64) NOT NULL,
              `City` varchar(64) NOT NULL,
              `District` varchar(64) NOT NULL,
              `Detail` varchar(256) NOT NULL,
              `Note` varchar(256) NULL,
              `ExpressCompany` varchar(64) NULL,
              `ExpressNumber` varchar(64) NULL,
              `CancellationReason` varchar(128) NULL,
              `PaymentExpiresAt` datetime(6) NOT NULL,
              `PaidAt` datetime(6) NULL,
              `ShippedAt` datetime(6) NULL,
              `ReceivedAt` datetime(6) NULL,
              `CompletedAt` datetime(6) NULL,
              `CancelledAt` datetime(6) NULL,
              `CreatedAt` datetime(6) NOT NULL,
              `UpdatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`Id`),
              UNIQUE KEY `IX_MallOrders_OrderNumber` (`OrderNumber`),
              KEY `IX_MallOrders_WxUserId_CreatedAt` (`WxUserId`,`CreatedAt`)
            ) CHARACTER SET=utf8mb4
            """,
            """
            CREATE TABLE IF NOT EXISTS `MallOrderItems` (
              `Id` char(36) NOT NULL,
              `OrderId` char(36) NOT NULL,
              `ProductId` char(36) NOT NULL,
              `SkuId` char(36) NOT NULL,
              `ProductName` varchar(120) NOT NULL,
              `SkuName` varchar(120) NOT NULL,
              `CoverImageUrl` varchar(512) NULL,
              `UnitPriceCents` int NOT NULL DEFAULT 0,
              `Quantity` int NOT NULL DEFAULT 1,
              `TotalCents` int NOT NULL DEFAULT 0,
              PRIMARY KEY (`Id`),
              KEY `IX_MallOrderItems_OrderId` (`OrderId`),
              CONSTRAINT `FK_MallOrderItems_MallOrders_OrderId` FOREIGN KEY (`OrderId`) REFERENCES `MallOrders` (`Id`) ON DELETE CASCADE
            ) CHARACTER SET=utf8mb4
            """
        };

        foreach (var statement in statements)
        {
            await db.Database.ExecuteSqlRawAsync(statement);
        }
    }

    /// <summary>
    /// 社区四张表。和商城一样，EnsureCreated 不会给已存在的库补表，这里显式兜底。
    /// </summary>
    private static async Task EnsureCommunityTablesAsync(AppDbContext db)
    {
        if (!db.Database.IsRelational())
        {
            return;
        }

        var statements = new[]
        {
            """
            CREATE TABLE IF NOT EXISTS `CommunityTopics` (
              `Id` char(36) NOT NULL,
              `Name` varchar(64) NOT NULL,
              `SortOrder` int NOT NULL DEFAULT 0,
              `IsEnabled` tinyint(1) NOT NULL DEFAULT 1,
              `PostCount` int NOT NULL DEFAULT 0,
              `CreatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`Id`),
              KEY `IX_CommunityTopics_SortOrder` (`SortOrder`)
            ) CHARACTER SET=utf8mb4
            """,
            """
            CREATE TABLE IF NOT EXISTS `CommunityPosts` (
              `Id` char(36) NOT NULL,
              `AuthorUserId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
              `TopicId` char(36) NULL,
              `Title` varchar(120) NOT NULL,
              `Content` longtext NOT NULL,
              `ImagesJson` longtext NULL,
              `Status` varchar(32) NOT NULL DEFAULT 'Pending',
              `ModerationNote` varchar(256) NULL,
              `IsPinned` tinyint(1) NOT NULL DEFAULT 0,
              `IsFeatured` tinyint(1) NOT NULL DEFAULT 0,
              `LikeCount` int NOT NULL DEFAULT 0,
              `CommentCount` int NOT NULL DEFAULT 0,
              `ViewCount` int NOT NULL DEFAULT 0,
              `CreatedAt` datetime(6) NOT NULL,
              `UpdatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`Id`),
              KEY `IX_CommunityPosts_Status_IsPinned_CreatedAt` (`Status`,`IsPinned`,`CreatedAt`),
              KEY `IX_CommunityPosts_TopicId_Status` (`TopicId`,`Status`),
              KEY `IX_CommunityPosts_AuthorUserId_CreatedAt` (`AuthorUserId`,`CreatedAt`),
              CONSTRAINT `FK_CommunityPosts_CommunityTopics_TopicId` FOREIGN KEY (`TopicId`) REFERENCES `CommunityTopics` (`Id`) ON DELETE SET NULL
            ) CHARACTER SET=utf8mb4
            """,
            """
            CREATE TABLE IF NOT EXISTS `CommunityComments` (
              `Id` char(36) NOT NULL,
              `PostId` char(36) NOT NULL,
              `AuthorUserId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
              `Content` varchar(1000) NOT NULL,
              `Status` varchar(32) NOT NULL DEFAULT 'Published',
              `CreatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`Id`),
              KEY `IX_CommunityComments_PostId_Status_CreatedAt` (`PostId`,`Status`,`CreatedAt`),
              KEY `IX_CommunityComments_AuthorUserId` (`AuthorUserId`),
              CONSTRAINT `FK_CommunityComments_CommunityPosts_PostId` FOREIGN KEY (`PostId`) REFERENCES `CommunityPosts` (`Id`) ON DELETE CASCADE
            ) CHARACTER SET=utf8mb4
            """,
            """
            CREATE TABLE IF NOT EXISTS `CommunityLikes` (
              `PostId` char(36) NOT NULL,
              `UserId` char(36) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
              `CreatedAt` datetime(6) NOT NULL,
              PRIMARY KEY (`PostId`,`UserId`),
              KEY `IX_CommunityLikes_UserId_CreatedAt` (`UserId`,`CreatedAt`),
              CONSTRAINT `FK_CommunityLikes_CommunityPosts_PostId` FOREIGN KEY (`PostId`) REFERENCES `CommunityPosts` (`Id`) ON DELETE CASCADE
            ) CHARACTER SET=utf8mb4
            """
        };

        foreach (var statement in statements)
        {
            await db.Database.ExecuteSqlRawAsync(statement);
        }
    }

    /// <summary>
    /// 默认话题。只在话题表为空时写入，运营改过之后不会被覆盖。
    /// </summary>
    private static async Task EnsureCommunitySeedAsync(AppDbContext db)
    {
        if (await db.CommunityTopics.AnyAsync())
        {
            return;
        }

        db.CommunityTopics.AddRange(
            new CommunityTopic { Id = Guid.NewGuid(), Name = "住宿体验", SortOrder = 1 },
            new CommunityTopic { Id = Guid.NewGuid(), Name = "城市漫游", SortOrder = 2 },
            new CommunityTopic { Id = Guid.NewGuid(), Name = "民宿日常", SortOrder = 3 },
            new CommunityTopic { Id = Guid.NewGuid(), Name = "好物分享", SortOrder = 4 });
    }

    /// <summary>
    /// 商城演示商品：只在分类表为空时写入，避免覆盖运营已经配置好的数据。
    /// </summary>
    private static async Task EnsureMallSeedAsync(AppDbContext db)
    {
        if (await db.ProductCategories.AnyAsync())
        {
            return;
        }

        var ingest = new ProductCategory
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000401"),
            Name = "民宿好物",
            SortOrder = 1
        };
        var bedding = new ProductCategory
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000402"),
            Name = "睡眠布草",
            SortOrder = 2
        };
        var local = new ProductCategory
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000403"),
            Name = "在地风味",
            SortOrder = 3
        };
        db.ProductCategories.AddRange(ingest, bedding, local);

        var products = new[]
        {
            BuildDemoProduct(
                "00000000-0000-0000-0000-000000000501",
                ingest,
                "民宿同款香薰礼盒",
                "雪松与白茶，一盒三个香型",
                "/static/prototype/store-hostel.jpg",
                12800,
                16800,
                60,
                new (string, string, int, int?, int)[]
                {
                    ("00000000-0000-0000-0000-000000000511", "三支装", 12800, 16800, 40),
                    ("00000000-0000-0000-0000-000000000512", "六支装", 21800, 28800, 20)
                }),
            BuildDemoProduct(
                "00000000-0000-0000-0000-000000000502",
                bedding,
                "全棉水洗四件套",
                "60 支长绒棉，裸睡级手感",
                "/static/prototype/store-city.jpg",
                43900,
                59900,
                30,
                new (string, string, int, int?, int)[]
                {
                    ("00000000-0000-0000-0000-000000000521", "1.5m 床", 43900, 59900, 15),
                    ("00000000-0000-0000-0000-000000000522", "1.8m 床", 46900, 62900, 15)
                }),
            BuildDemoProduct(
                "00000000-0000-0000-0000-000000000503",
                bedding,
                "记忆棉护颈枕",
                "慢回弹，附赠可拆洗枕套",
                "/static/prototype/home-hero.jpg",
                15900,
                19900,
                80,
                new (string, string, int, int?, int)[]
                {
                    ("00000000-0000-0000-0000-000000000531", "标准款", 15900, 19900, 50),
                    ("00000000-0000-0000-0000-000000000532", "加高款", 17900, 21900, 30)
                }),
            BuildDemoProduct(
                "00000000-0000-0000-0000-000000000504",
                local,
                "手作桂花乌龙",
                "本地茶园拼配，冷泡更清爽",
                "/static/prototype/store-hostel.jpg",
                6800,
                8800,
                120,
                new (string, string, int, int?, int)[]
                {
                    ("00000000-0000-0000-0000-000000000541", "50g 罐装", 6800, 8800, 80),
                    ("00000000-0000-0000-0000-000000000542", "100g 礼盒", 11800, 15800, 40)
                }),
            BuildDemoProduct(
                "00000000-0000-0000-0000-000000000505",
                ingest,
                "亚麻拖鞋两双装",
                "透气不闷脚，旅途备用",
                "/static/prototype/store-city.jpg",
                3900,
                null,
                200,
                new (string, string, int, int?, int)[]
                {
                    ("00000000-0000-0000-0000-000000000551", "米白", 3900, null, 100),
                    ("00000000-0000-0000-0000-000000000552", "雾灰", 3900, null, 100)
                }),
            BuildDemoProduct(
                "00000000-0000-0000-0000-000000000506",
                local,
                "山野蜂蜜 500g",
                "一年一取，结晶属正常现象",
                "/static/prototype/home-hero.jpg",
                8800,
                10800,
                50,
                new (string, string, int, int?, int)[]
                {
                    ("00000000-0000-0000-0000-000000000561", "500g 单瓶", 8800, 10800, 50)
                })
        };
        db.Products.AddRange(products);
    }

    private static Product BuildDemoProduct(
        string id,
        ProductCategory category,
        string name,
        string subtitle,
        string cover,
        int priceCents,
        int? originalPriceCents,
        int stock,
        (string Id, string Name, int PriceCents, int? OriginalPriceCents, int Stock)[] skus)
    {
        var product = new Product
        {
            Id = Guid.Parse(id),
            CategoryId = category.Id,
            Name = name,
            Subtitle = subtitle,
            CoverImageUrl = cover,
            ImagesJson = JsonSerializer.Serialize(new[] { cover }),
            DetailHtml = $"<p>{subtitle}</p><p>本商品为择居民宿自营，支持 7 天无理由退换（不影响二次销售）。</p>",
            PriceCents = priceCents,
            OriginalPriceCents = originalPriceCents,
            Stock = stock,
            SalesCount = 0,
            Status = ProductStatuses.Active,
            SortOrder = 0
        };
        for (var index = 0; index < skus.Length; index++)
        {
            var sku = skus[index];
            product.Skus.Add(new ProductSku
            {
                Id = Guid.Parse(sku.Id),
                ProductId = product.Id,
                Name = sku.Name,
                PriceCents = sku.PriceCents,
                OriginalPriceCents = sku.OriginalPriceCents,
                Stock = sku.Stock,
                SortOrder = index,
                IsEnabled = true
            });
        }

        return product;
    }

    private static async Task EnsureWithdrawalColumnsAsync(AppDbContext db)
    {
        if (!db.Database.IsRelational()) return;

        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != System.Data.ConnectionState.Open;
        if (openedHere) await connection.OpenAsync();

        try
        {
            async Task<bool> ColumnExistsAsync(string tableName, string columnName)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS " +
                                      "WHERE LOWER(TABLE_SCHEMA) = LOWER(DATABASE()) " +
                                      "AND LOWER(TABLE_NAME) = LOWER(@tableName) " +
                                      "AND LOWER(COLUMN_NAME) = LOWER(@columnName)";
                var tableParameter = command.CreateParameter();
                tableParameter.ParameterName = "@tableName";
                tableParameter.Value = tableName;
                command.Parameters.Add(tableParameter);
                var columnParameter = command.CreateParameter();
                columnParameter.ParameterName = "@columnName";
                columnParameter.Value = columnName;
                command.Parameters.Add(columnParameter);
                return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
            }

            async Task<bool> IndexExistsAsync(string indexName)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS " +
                                      "WHERE LOWER(TABLE_SCHEMA) = LOWER(DATABASE()) " +
                                      "AND LOWER(TABLE_NAME) = LOWER('WithdrawalRecords') " +
                                      "AND LOWER(INDEX_NAME) = LOWER(@indexName)";
                var parameter = command.CreateParameter();
                parameter.ParameterName = "@indexName";
                parameter.Value = indexName;
                command.Parameters.Add(parameter);
                return Convert.ToInt32(await command.ExecuteScalarAsync()) > 0;
            }

            var storeColumns = new[]
            {
                (Name: "PayoutAccountName", Definition: "varchar(100) NULL"),
                (Name: "PayoutBankName", Definition: "varchar(120) NULL"),
                (Name: "PayoutBankBranch", Definition: "varchar(200) NULL"),
                (Name: "PayoutCardNumberProtected", Definition: "varchar(1200) NULL")
            };
            foreach (var column in storeColumns)
            {
                if (await ColumnExistsAsync("Stores", column.Name)) continue;
                await using var command = connection.CreateCommand();
                command.CommandText = $"ALTER TABLE `Stores` ADD COLUMN `{column.Name}` {column.Definition}";
                await command.ExecuteNonQueryAsync();
            }

            var withdrawalColumns = new[]
            {
                (Name: "WithdrawalNumber", Definition: "varchar(32) NOT NULL DEFAULT ''"),
                (Name: "PayoutAccountName", Definition: "varchar(100) NOT NULL DEFAULT ''"),
                (Name: "PayoutBankName", Definition: "varchar(120) NOT NULL DEFAULT ''"),
                (Name: "PayoutBankBranch", Definition: "varchar(200) NOT NULL DEFAULT ''"),
                (Name: "PayoutCardNumberProtected", Definition: "varchar(1200) NOT NULL DEFAULT ''"),
                (Name: "IdempotencyKey", Definition: "varchar(64) NULL"),
                (Name: "ActualAmountCents", Definition: "int NULL"),
                (Name: "PaymentVoucherUrl", Definition: "varchar(500) NULL"),
                (Name: "PaymentReference", Definition: "varchar(120) NULL"),
                (Name: "CompletedByAdminId", Definition: "char(36) NULL"),
                (Name: "CompletedAt", Definition: "datetime(6) NULL")
            };
            foreach (var column in withdrawalColumns)
            {
                if (await ColumnExistsAsync("WithdrawalRecords", column.Name)) continue;
                await using var command = connection.CreateCommand();
                command.CommandText = $"ALTER TABLE `WithdrawalRecords` ADD COLUMN `{column.Name}` {column.Definition}";
                await command.ExecuteNonQueryAsync();
            }

            await using (var updateNumbers = connection.CreateCommand())
            {
                updateNumbers.CommandText = "UPDATE `WithdrawalRecords` " +
                                            "SET `WithdrawalNumber` = CONCAT('WD', UPPER(LEFT(REPLACE(CAST(`Id` AS char), '-', ''), 30))) " +
                                            "WHERE `WithdrawalNumber` = ''";
                await updateNumbers.ExecuteNonQueryAsync();
            }

            if (!await IndexExistsAsync("IX_WithdrawalRecords_WithdrawalNumber"))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE UNIQUE INDEX `IX_WithdrawalRecords_WithdrawalNumber` " +
                                      "ON `WithdrawalRecords` (`WithdrawalNumber`)";
                await command.ExecuteNonQueryAsync();
            }
            if (!await IndexExistsAsync("IX_WithdrawalRecords_StoreId_IdempotencyKey"))
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "CREATE UNIQUE INDEX `IX_WithdrawalRecords_StoreId_IdempotencyKey` " +
                                      "ON `WithdrawalRecords` (`StoreId`, `IdempotencyKey`)";
                await command.ExecuteNonQueryAsync();
            }

            await using var migrateStatuses = connection.CreateCommand();
            migrateStatuses.CommandText = "UPDATE `WithdrawalRecords` SET `Status` = 'Processing', `UpdatedAt` = UTC_TIMESTAMP(6) " +
                                          "WHERE `Status` = 'Approved'";
            await migrateStatuses.ExecuteNonQueryAsync();
        }
        finally
        {
            if (openedHere) await connection.CloseAsync();
        }
    }

    private static async Task<Dictionary<string, Role>> SeedRolesAsync(AppDbContext db)
    {
        var definitions = new[]
        {
            (Id: "00000000-0000-0000-0000-000000000101", Name: SystemRoles.Admin, Code: RoleCodes.SystemAdmin),
            (Id: "00000000-0000-0000-0000-000000000102", Name: SystemRoles.Operations, Code: RoleCodes.Operations),
            (Id: "00000000-0000-0000-0000-000000000103", Name: SystemRoles.Finance, Code: RoleCodes.Finance),
            (Id: "00000000-0000-0000-0000-000000000104", Name: SystemRoles.StoreAdmin, Code: RoleCodes.StoreAdmin),
            (Id: "00000000-0000-0000-0000-000000000105", Name: SystemRoles.StoreStaff, Code: RoleCodes.StoreStaff)
        };

        var result = new Dictionary<string, Role>();
        foreach (var definition in definitions)
        {
            var role = await db.Roles.SingleOrDefaultAsync(x => x.Code == definition.Code);
            if (role is null)
            {
                role = new Role
                {
                    Id = Guid.Parse(definition.Id),
                    Name = definition.Name,
                    Code = definition.Code
                };
                db.Roles.Add(role);
            }
            result[definition.Code] = role;
        }

        return result;
    }

    private static async Task SeedAdminAsync(
        AppDbContext db,
        IConfiguration? configuration,
        IPasswordHasher<AdminUser> passwordHasher,
        IReadOnlyDictionary<string, Role> roles)
    {
        var seedPassword = configuration?.GetValue<string>("Seed:AdminPassword");
        if (string.IsNullOrWhiteSpace(seedPassword))
        {
            seedPassword = DefaultAdminPassword;
        }

        var adminRole = roles[RoleCodes.SystemAdmin];
        var admin = await db.AdminUsers.SingleOrDefaultAsync(x => x.Username == "admin");
        if (admin is null)
        {
            admin = new AdminUser
            {
                Id = Guid.Parse("00000000-0000-0000-0000-000000000201"),
                Username = "admin",
                DisplayName = "系统管理员",
                IsEnabled = true
            };
            admin.PasswordHash = passwordHasher.HashPassword(admin, seedPassword);
            // 初始口令一律标记为「必须修改」，登录后不完成改密无法使用管理接口。
            admin.MustChangePassword = true;
            db.AdminUsers.Add(admin);
        }

        if (!await db.AdminUserRoles.AnyAsync(x => x.AdminUserId == admin.Id && x.RoleId == adminRole.Id))
        {
            db.AdminUserRoles.Add(new AdminUserRole { AdminUserId = admin.Id, RoleId = adminRole.Id });
        }
    }

    /// <summary>
    /// 权限菜单、筛选字典、订阅消息模板：属于系统配置，不随业务数据清空。
    /// </summary>
    private static async Task SeedConfigurationAsync(AppDbContext db)
    {
        if (!await db.PermissionMenus.AnyAsync())
        {
            var menuDefinitions = new[]
            {
                ("finance", "财务统计", "wallet", "/pages/merchant/finance"),
                ("rooms", "房间管理", "house", "/pages/merchant/rooms"),
                ("orders", "订单管理", "receipt", "/pages/merchant/orders"),
                ("verify", "扫码核销", "qr", "/pages/merchant/verify"),
                ("records", "核销记录", "document", "/pages/merchant/records"),
                ("staff", "员工管理", "group", "/pages/merchant/staff"),
                ("property", "民宿管理", "store", "/pages/merchant/apply"),
                ("publish", "发布房源", "plus", "/pages/merchant/publish"),
                ("reviews", "评价管理", "star", "/pages/merchant/reviews"),
                ("coupon", "优惠券管理", "document", "/pages/merchant/coupons"),
                ("settings", "民宿设置", "settings", "/pages/merchant/settings"),
                ("subscriptions", "订阅消息", "document", "/pages/merchant/messages"),
                ("notice", "预定须知", "document", "/pages/merchant/notice")
            };
            for (var index = 0; index < menuDefinitions.Length; index++)
            {
                var definition = menuDefinitions[index];
                db.PermissionMenus.Add(new PermissionMenu
                {
                    Key = definition.Item1,
                    Title = definition.Item2,
                    IconKey = definition.Item3,
                    Route = definition.Item4,
                    Weight = index + 1,
                    Status = "normal"
                });
            }
        }

        var propertyMenu = await db.PermissionMenus.SingleOrDefaultAsync(x => x.Key == "property");
        if (propertyMenu is not null && propertyMenu.Route == "/pages/merchant/index")
        {
            propertyMenu.Route = "/pages/merchant/apply";
            propertyMenu.UpdatedAt = DateTime.UtcNow;
        }
        // 兼容早于「预定须知」上线前初始化的老库，补插一条菜单。
        // 注意：上面 13 条里已经含 notice，而 AnyAsync 只查数据库、查不到尚未 SaveChanges 的新增实体，
        // 空库首次初始化时必须同时检查本地跟踪，否则会给同一个主键 Key 添加两次而抛 IdentityMap 冲突。
        var hasNoticeMenu = await db.PermissionMenus.AnyAsync(x => x.Key == "notice") ||
                            db.PermissionMenus.Local.Any(x => x.Key == "notice");
        if (!hasNoticeMenu)
        {
            db.PermissionMenus.Add(new PermissionMenu
            {
                Key = "notice",
                Title = "预定须知",
                IconKey = "document",
                Route = "/pages/merchant/notice",
                Weight = 13,
                Status = "normal",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }

        await SeedManagedItemsAsync(db, "levels", new object[]
        {
            new { name = "无等级", description = "普通民宿", sort = 1, status = "active" },
            new { name = "优质民宿", description = "服务和房源质量稳定", sort = 2, status = "active" }
        });
        // 房间表单的标签 / 服务 / 设施字典。按名称幂等补齐，不覆盖管理端后续修改。
        await EnsureManagedItemsAsync(db, "tags", new object[]
        {
            new { name = "亲子友好", color = "#16b79a", usage = 0, status = "active", sort = 1 },
            new { name = "近地铁", color = "#4387d6", usage = 0, status = "active", sort = 2 },
            new { name = "交通方便", color = "#16b79a", usage = 0, status = "active", sort = 3 },
            new { name = "近景区", color = "#2aa9a9", usage = 0, status = "active", sort = 4 },
            new { name = "近商圈", color = "#4387d6", usage = 0, status = "active", sort = 5 },
            new { name = "现代风", color = "#6f8085", usage = 0, status = "active", sort = 6 },
            new { name = "超赞房东", color = "#f59e0b", usage = 0, status = "active", sort = 7 },
            new { name = "私家花园", color = "#10b981", usage = 0, status = "active", sort = 8 }
        });
        await EnsureManagedItemsAsync(db, "services", new object[]
        {
            new { name = "围炉煮茶", status = "active", sort = 1 },
            new { name = "免费接送", status = "active", sort = 2 },
            new { name = "前台接待", status = "active", sort = 3 },
            new { name = "管家服务", status = "active", sort = 4 },
            new { name = "行李寄存", status = "active", sort = 5 },
            new { name = "免费停车", status = "active", sort = 6 },
            new { name = "国内长途", status = "active", sort = 7 },
            new { name = "早餐服务", status = "active", sort = 8 }
        });
        await EnsureManagedItemsAsync(db, "facilities", new object[]
        {
            new { name = "独立卫浴", category = "卫浴设施", status = "active", sort = 1 },
            new { name = "无线网络", category = "基础设施", status = "active", sort = 2 },
            new { name = "空调", category = "基础设施", status = "active", sort = 3 },
            new { name = "网络电视", category = "基础设施", status = "active", sort = 4 },
            new { name = "地暖", category = "基础设施", status = "active", sort = 5 },
            new { name = "窗户", category = "基础设施", status = "active", sort = 6 },
            new { name = "零食、水", category = "基础设施", status = "active", sort = 7 },
            new { name = "零食、冰箱", category = "基础设施", status = "active", sort = 8 },
            new { name = "电吹风", category = "卫浴设施", status = "active", sort = 9 },
            new { name = "热水", category = "卫浴设施", status = "active", sort = 10 },
            new { name = "吹风机", category = "卫浴设施", status = "active", sort = 11 },
            new { name = "热水淋浴", category = "卫浴设施", status = "active", sort = 12 },
            new { name = "浴缸", category = "卫浴设施", status = "active", sort = 13 }
        });
        await EnsureManagedItemsAsync(db, "nearbyFacilities", new object[]
        {
            new { name = "医院", status = "active", sort = 1 },
            new { name = "商场", status = "active", sort = 2 },
            new { name = "餐厅", status = "active", sort = 3 },
            new { name = "便利店", status = "active", sort = 4 },
            new { name = "超市", status = "active", sort = 5 },
            new { name = "公交站", status = "active", sort = 6 },
            new { name = "景区入口", status = "active", sort = 7 }
        });
        await SeedManagedItemsAsync(db, "common", new object[]
        {
            new { name = "默认入住时间", key = "checkin.time", value = "14:00", status = "enabled" },
            new { name = "默认退房时间", key = "checkout.time", value = "12:00", status = "enabled" }
        });
        await SeedManagedItemsAsync(db, "carousel", new object[]
        {
            new { name = "首页首屏", image = "/static/prototype/home-hero.jpg", badge = "官方直营 · 连住特惠", title = "寻一处静谧，归心旅途", subtitle = "阳光实木套房与极简美学空间现已开放", link = "", sort = 1, status = "active" },
            new { name = "城市精选", image = "/static/prototype/store-city.jpg", badge = "城市精选 · 即时房态", title = "住进城市，走近风景", subtitle = "通勤、旅行与周末短住，都有合适的落脚点", link = "", sort = 2, status = "active" },
            new { name = "青年友好", image = "/static/prototype/store-hostel.jpg", badge = "青年友好 · 轻装出发", title = "今晚就住得舒服", subtitle = "整洁床位与安心服务，轻松开启下一段行程", link = "", sort = 3, status = "active" }
        });

        await SeedSubscriptionTemplatesAsync(db);
        await SeedContentAsync(db);
    }

    /// <summary>
    /// 少量样例业务数据：2 家门店、4 个房型（含 1 个待审核）、2 个用户、4 张订单。
    /// </summary>
    private static async Task SeedDemoBusinessAsync(
        AppDbContext db,
        IPasswordHasher<AdminUser> passwordHasher,
        IReadOnlyDictionary<string, Role> roles)
    {
        var shanghai = new Store
        {
            Id = ShanghaiStoreId,
            Code = "SH-PPL",
            Name = "上海人民广场店",
            Status = StoreStatuses.Active,
            Description = "靠近人民广场地铁站，步行 5 分钟到南京路。",
            Province = "上海市",
            City = "上海市",
            District = "黄浦区",
            Address = "人民广场演示路 1 号",
            StandardAddress = "上海市黄浦区人民广场演示路1号",
            Phone = "021-60000001",
            Longitude = 121.473701m,
            Latitude = 31.230416m,
            CoordinateSource = "Seed",
            CoordinatesUpdatedAt = DateTime.UtcNow,
            Rating = 4.8m,
            SortOrder = 1,
            // 开发演示账号（dev-user-001）作为该门店归属人，登录后可在小程序看到商家中心。
            OwnerUsername = "dev-user-001",
            OwnerName = "演示店主",
            OwnerPhone = "13800000001"
        };
        var hangzhou = new Store
        {
            Id = HangzhouStoreId,
            Code = "HZ-WEST",
            Name = "杭州西湖店",
            Status = StoreStatuses.Active,
            Description = "步行 10 分钟到西湖断桥，周边餐饮便利。",
            Province = "浙江省",
            City = "杭州市",
            District = "西湖区",
            Address = "西湖演示路 8 号",
            StandardAddress = "浙江省杭州市西湖区西湖演示路8号",
            Phone = "0571-60000002",
            Longitude = 120.149620m,
            Latitude = 30.242480m,
            CoordinateSource = "Seed",
            CoordinatesUpdatedAt = DateTime.UtcNow,
            Rating = 4.6m,
            SortOrder = 2
        };
        db.Stores.AddRange(shanghai, hangzhou);
        db.AdminManagedItems.Add(new AdminManagedItem
        {
            Id = Guid.NewGuid(),
            ResourceType = $"merchant_coupons:{shanghai.Id}",
            DataJson = JsonSerializer.Serialize(new object[]
            {
                new { Id = "coupon-001", Name = "新客立减券", AmountCents = 2000, Threshold = "满200可用", Stock = 50, Used = 8, Status = "生效中", CreatedAt = DateTime.UtcNow },
                new { Id = "coupon-002", Name = "周末房费券", AmountCents = 5000, Threshold = "满400可用", Stock = 20, Used = 20, Status = "已结束", CreatedAt = DateTime.UtcNow.AddDays(-30) }
            }),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        });

        var roomTypes = new[]
        {
            new RoomType
            {
                Id = StandardRoomId,
                StoreId = shanghai.Id,
                Name = "标准大床房",
                Kind = RoomTypeKinds.PrivateRoom,
                BedCount = 1,
                MaxGuests = 2,
                BasePriceCents = 26800,
                Description = "独立房间，1.8m 大床，适合 1-2 位入住。",
                FacilitiesJson = "[\"独立卫浴\",\"空调\",\"无线网络\"]",
                CheckInTime = "当天14:00后",
                CheckOutTime = "次日12:00前",
                CancellationRule = "入住前24小时可免费取消",
                DefaultInventory = 4,
                SortOrder = 1
            },
            new RoomType
            {
                Id = BedRoomId,
                StoreId = shanghai.Id,
                Name = "女生四人间床位",
                Kind = RoomTypeKinds.Bed,
                BedCount = 4,
                MaxGuests = 1,
                BasePriceCents = 8800,
                Gender = "Female",
                Description = "女生多人间，按床位预订。",
                FacilitiesJson = "[\"公共卫浴\",\"储物柜\",\"无线网络\"]",
                CheckInTime = "当天14:00后",
                CheckOutTime = "次日12:00前",
                CancellationRule = "入住前24小时可免费取消",
                DefaultInventory = 6,
                SortOrder = 2
            },
            new RoomType
            {
                Id = LakeViewRoomId,
                StoreId = hangzhou.Id,
                Name = "西湖景观双床房",
                Kind = RoomTypeKinds.PrivateRoom,
                BedCount = 2,
                MaxGuests = 2,
                BasePriceCents = 39800,
                Description = "双床独立房间，可看到西湖方向景观。",
                FacilitiesJson = "[\"独立卫浴\",\"空调\",\"无线网络\",\"景观\"]",
                CheckInTime = "当天14:00后",
                CheckOutTime = "次日12:00前",
                CancellationRule = "入住前48小时可免费取消",
                DefaultInventory = 3,
                SortOrder = 1
            },
            new RoomType
            {
                Id = PendingRoomId,
                StoreId = hangzhou.Id,
                Name = "庭院大床房（待审核）",
                LongName = "西湖旁待审核庭院大床房",
                Kind = RoomTypeKinds.PrivateRoom,
                BedCount = 1,
                MaxGuests = 2,
                BasePriceCents = 32800,
                Description = "用于验证房型审核流程的样例房间。",
                FacilitiesJson = "[\"独立卫浴\",\"无线网络\"]",
                CheckInTime = "当天14:00后",
                CheckOutTime = "次日12:00前",
                CancellationRule = "入住前24小时可免费取消",
                DefaultInventory = 2,
                IsPublished = false,
                IsDraft = true,
                ApprovalStatus = "PendingReview",
                SortOrder = 2
            }
        };
        db.RoomTypes.AddRange(roomTypes);

        foreach (var roomType in roomTypes)
        {
            var resourceCount = roomType.DefaultInventory;
            for (var index = 1; index <= resourceCount; index++)
            {
                db.RoomUnits.Add(new RoomUnit
                {
                    Id = Guid.NewGuid(),
                    StoreId = roomType.StoreId,
                    RoomTypeId = roomType.Id,
                    Code = roomType.Kind == RoomTypeKinds.Bed ? $"床位-{index:00}" : $"房间-{index:000}",
                    Kind = roomType.Kind == RoomTypeKinds.Bed ? "Bed" : "Room",
                    Gender = roomType.Gender,
                    Status = "Available"
                });
            }
        }

        // 未来 60 天的价格与库存：周末上浮 20%，方便验证报价和库存扣减。
        var start = DateTime.Today;
        foreach (var roomType in roomTypes)
        {
            // 与商家后台新建房型保持一致：预置 180 天库存与价格，日历可选范围才不会断层。
            for (var offset = 0; offset < 180; offset++)
            {
                var date = start.AddDays(offset);
                var isWeekend = date.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday;
                db.PriceCalendars.Add(new PriceCalendar
                {
                    Id = Guid.NewGuid(),
                    StoreId = roomType.StoreId,
                    RoomTypeId = roomType.Id,
                    Date = date,
                    PriceCents = (int)Math.Round(roomType.BasePriceCents * (isWeekend ? 1.2m : 1m)),
                    Source = isWeekend ? "Weekend" : "Seed"
                });
                db.InventoryDailies.Add(new InventoryDaily
                {
                    Id = Guid.NewGuid(),
                    StoreId = roomType.StoreId,
                    RoomTypeId = roomType.Id,
                    Date = date,
                    TotalQuantity = roomType.DefaultInventory,
                    LockedQuantity = 0,
                    SoldQuantity = 0
                });
            }
        }

        var demoUser = new WxUser
        {
            Id = DemoUserId,
            OpenId = "dev-user-001",
            Nickname = "测试用户",
            PhoneNumber = "13800000000",
            CreatedAt = DateTime.UtcNow.AddDays(-30),
            LastLoginAt = DateTime.UtcNow.AddHours(-2)
        };
        var secondUser = new WxUser
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000302"),
            OpenId = "dev-user-002",
            Nickname = "体验用户",
            PhoneNumber = "13900000000",
            CreatedAt = DateTime.UtcNow.AddDays(-12),
            LastLoginAt = DateTime.UtcNow.AddDays(-1)
        };
        db.WxUsers.AddRange(demoUser, secondUser);

        // 门店管理员样例，用于验证门店维度的数据隔离。
        var storeAdmin = new AdminUser
        {
            Id = Guid.Parse("00000000-0000-0000-0000-000000000202"),
            Username = "shanghai_admin",
            DisplayName = "上海店管理员",
            StoreId = shanghai.Id,
            IsEnabled = true
        };
        storeAdmin.PasswordHash = passwordHasher.HashPassword(storeAdmin, DefaultAdminPassword);
        storeAdmin.MustChangePassword = true;
        db.AdminUsers.Add(storeAdmin);
        db.AdminUserRoles.Add(new AdminUserRole { AdminUserId = storeAdmin.Id, RoleId = roles[RoleCodes.StoreAdmin].Id });
        db.StoreStaffProfiles.Add(new StoreStaffProfile
        {
            AdminUserId = storeAdmin.Id,
            Gender = "男",
            PermissionKeysJson = JsonSerializer.Serialize(new[] { "rooms", "orders", "verify", "records" })
        });

        var today = DateTime.Today;
        var orderedRoomTypes = roomTypes.ToDictionary(x => x.Id);

        // 1) 待支付：库存处于锁定状态，支付后转为已售。
        await AddDemoOrderAsync(
            db,
            demoUser,
            orderedRoomTypes[StandardRoomId],
            "TCP202610010001",
            today.AddDays(1),
            today.AddDays(2),
            quantity: 1,
            guestCount: 1,
            totalAmountCents: 26800,
            status: OrderStatuses.PendingPayment,
            paymentStatus: "Unpaid",
            sold: false,
            paymentExpiresAt: DateTime.UtcNow.AddHours(12));

        // 2) 已支付待入住：验证订单详情、取消与退款入口。
        await AddDemoOrderAsync(
            db,
            demoUser,
            orderedRoomTypes[BedRoomId],
            "TCP202610010002",
            today.AddDays(3),
            today.AddDays(5),
            quantity: 1,
            guestCount: 1,
            totalAmountCents: 17600,
            status: OrderStatuses.PaidPendingVerification,
            paymentStatus: "Paid",
            sold: true);

        // 3) 已完成：可以写评价、看历史订单。
        await AddDemoOrderAsync(
            db,
            demoUser,
            orderedRoomTypes[StandardRoomId],
            "TCP202609200003",
            today.AddDays(-10),
            today.AddDays(-9),
            quantity: 1,
            guestCount: 1,
            totalAmountCents: 26800,
            status: OrderStatuses.Completed,
            paymentStatus: "Paid",
            sold: true,
            completed: true,
            review: true);

        // 4) 退款审核中：验证后台退款审核流程。
        await AddDemoOrderAsync(
            db,
            demoUser,
            orderedRoomTypes[LakeViewRoomId],
            "TCP202610010004",
            today.AddDays(6),
            today.AddDays(7),
            quantity: 1,
            guestCount: 2,
            totalAmountCents: 39800,
            status: OrderStatuses.Refunding,
            paymentStatus: "Paid",
            sold: true,
            refund: true);
    }

    private static async Task AddDemoOrderAsync(
        AppDbContext db,
        WxUser user,
        RoomType roomType,
        string orderNumber,
        DateTime checkIn,
        DateTime checkOut,
        int quantity,
        int guestCount,
        int totalAmountCents,
        string status,
        string paymentStatus,
        bool sold,
        bool refund = false,
        bool review = false,
        bool completed = false,
        DateTime? paymentExpiresAt = null)
    {
        var order = new BookingOrder
        {
            Id = Guid.NewGuid(),
            OrderNumber = orderNumber,
            WxUserId = user.Id,
            WxUserNickname = user.Nickname,
            VerificationCode = paymentStatus == "Paid" && status == OrderStatuses.PaidPendingVerification
                ? Guid.NewGuid().ToString("N")
                : null,
            StoreId = roomType.StoreId,
            RoomTypeId = roomType.Id,
            CheckIn = checkIn.Date,
            CheckOut = checkOut.Date,
            Quantity = quantity,
            GuestCount = guestCount,
            TotalAmountCents = totalAmountCents,
            Status = status,
            PaymentStatus = paymentStatus,
            GuestSnapshotJson = "[{\"name\":\"张三\",\"identity\":\"410***********1234\",\"phone\":\"138****8888\"}]",
            PriceSnapshotJson = $"{{\"nightlyPriceCents\":{roomType.BasePriceCents},\"nights\":{Math.Max(1, (checkOut.Date - checkIn.Date).Days)}}}",
            PaymentExpiresAt = paymentExpiresAt ?? DateTime.UtcNow.AddMinutes(15),
            CreatedAt = DateTime.UtcNow.AddHours(-2),
            UpdatedAt = DateTime.UtcNow
        };
        db.BookingOrders.Add(order);

        var inventories = await db.InventoryDailies
            .Where(x => x.RoomTypeId == roomType.Id && x.Date >= checkIn.Date && x.Date < checkOut.Date)
            .ToListAsync();
        foreach (var inventory in inventories)
        {
            if (sold)
            {
                inventory.SoldQuantity += quantity;
            }
            else
            {
                inventory.LockedQuantity += quantity;
            }
        }

        if (paymentStatus == "Paid")
        {
            db.PaymentRecords.Add(new PaymentRecord
            {
                Id = Guid.NewGuid(),
                OrderId = order.Id,
                TransactionNumber = $"SEED_{orderNumber}",
                AmountCents = totalAmountCents,
                Status = "Paid",
                PaidAt = DateTime.UtcNow.AddHours(-1)
            });
        }

        if (completed)
        {
            order.CheckedInAt = order.CheckIn.AddHours(14);
            order.CheckedOutAt = order.CheckOut.AddHours(-4);
        }

        if (refund)
        {
            db.RefundRecords.Add(new RefundRecord
            {
                Id = Guid.NewGuid(),
                OrderId = order.Id,
                RefundNumber = $"RF{orderNumber[3..]}",
                AmountCents = totalAmountCents,
                Reason = "行程调整",
                Status = "PendingReview",
                OriginalOrderStatus = OrderStatuses.PaidPendingVerification,
                RequestedByUserId = user.Id
            });
        }

        if (review)
        {
            var reviewEntity = new Review
            {
                Id = Guid.NewGuid(),
                OrderId = order.Id,
                WxUserId = user.Id,
                StoreId = roomType.StoreId,
                RoomTypeId = roomType.Id,
                RoomRating = 5,
                StoreRating = 5,
                Content = "位置很方便，房间干净，下次还会来。",
                CreatedAt = DateTime.UtcNow.AddDays(-8)
            };
            db.Reviews.Add(reviewEntity);
            db.ReviewModerations.Add(new ReviewModeration
            {
                ReviewId = reviewEntity.Id,
                Status = ReviewStatuses.Published,
                ReviewedAt = DateTime.UtcNow.AddDays(-8)
            });
        }
    }

    /// <summary>
    /// 攻略文章与平台公告属于内容配置，跟随配置种子写入；已存在时不覆盖运营人员后的修改。
    /// </summary>
    private static async Task SeedContentAsync(AppDbContext db)
    {
        if (!await db.AdminManagedItems.AnyAsync(x => x.ResourceType == "articles"))
        {
            var articles = new object[]
            {
                new
                {
                    Id = "autumn-nearby",
                    Title = "早上好！从附近开始一段清爽舒心的秋日漫居旅程",
                    Subtitle = "出行攻略 / 官方精选",
                    Author = "择居青旅生活局",
                    PublishedAt = "2026-09-30",
                    ReadCount = 1420,
                    CoverImage = "/static/prototype/home-hero.jpg",
                    Caption = "上海人民广场店 · 晨光与原木茶室",
                    StoreId = ShanghaiStoreId.ToString(),
                    Sections = new object[]
                    {
                        new { Type = "quote", Text = "秋风渐起，逃离城市喧嚣并不需要太远跋涉。择居青旅为您甄选城市中心偏中取静的质感住所，无论是独自放空、好友小聚还是青年创客同行，这里都有恰到好处的停留方式。" },
                        new { Type = "heading", Text = "01　从附近开始，给旅途减一点负担" },
                        new { Type = "paragraph", Text = "距离地铁、商圈和公园都不远的门店，适合临时起意的短途出行。抵达后可以把时间留给散步、阅读和一顿慢慢吃完的晚餐，而不是消耗在往返路上。" },
                        new { Type = "heading", Text = "02　选一间适合自己的房间" },
                        new { Type = "paragraph", Text = "喜欢安静，可以选择采光好的独立大床房；和朋友同行，可以看看双床房或多人间床位。先确定入住日期和人数，再根据设施、价格和评价做决定，会比只看一张照片更可靠。" },
                        new { Type = "heading", Text = "03　把入住变成旅途的一部分" },
                        new { Type = "paragraph", Text = "提前保存门店地址，打开导航入口，抵达时直接联系前台。需要寄存行李或调整入住时间，也可以在订单详情里联系官方客服和门店管家。" }
                    },
                    Related = new object[]
                    {
                        new { Title = "一张地图，发现城市里的安静角落", Desc = "附近门店与周末散步路线", Image = "/static/prototype/store-city.jpg", ArticleId = "quiet-corner-map" },
                        new { Title = "入住前要准备的 5 件小事", Desc = "让抵达和离店都更从容", Image = "/static/prototype/store-hostel.jpg", ArticleId = "checkin-checklist" }
                    }
                },
                new
                {
                    Id = "quiet-corner-map",
                    Title = "一张地图，发现城市里的安静角落",
                    Subtitle = "城市漫游 / 附近灵感",
                    Author = "择居青旅内容团队",
                    PublishedAt = "2026-09-18",
                    ReadCount = 860,
                    CoverImage = "/static/prototype/store-city.jpg",
                    Caption = "从门店出发，步行即可抵达的城市角落",
                    StoreId = HangzhouStoreId.ToString(),
                    Sections = new object[]
                    {
                        new { Type = "paragraph", Text = "把地图缩小一点，只保留门店、咖啡馆、书店和公园。你会发现，真正让一趟短途旅行舒服的，往往不是打卡了多少景点，而是留出了多少不赶时间的空白。" },
                        new { Type = "heading", Text = "01　以门店为圆心，画一个 2 公里生活圈" },
                        new { Type = "paragraph", Text = "步行 20 分钟能到达的地方，通常藏着最日常的城市表情。早餐铺、社区公园和独立书店，比热门商圈更适合慢慢逛。" },
                        new { Type = "heading", Text = "02　把雨天和夜晚也安排进去" },
                        new { Type = "paragraph", Text = "出发前看一眼天气，给室内展馆和夜间散步各留一个备选。这样即使计划被打乱，也不会把时间浪费在临时搜索上。" }
                    },
                    Related = new object[]
                    {
                        new { Title = "早上好！从附近开始一段清爽舒心的秋日漫居旅程", Desc = "出行攻略 / 官方精选", Image = "/static/prototype/home-hero.jpg", ArticleId = "autumn-nearby" },
                        new { Title = "入住前要准备的 5 件小事", Desc = "让抵达和离店都更从容", Image = "/static/prototype/store-hostel.jpg", ArticleId = "checkin-checklist" }
                    }
                },
                new
                {
                    Id = "checkin-checklist",
                    Title = "入住前要准备的 5 件小事",
                    Subtitle = "入住指南 / 新手必读",
                    Author = "择居青旅客服团队",
                    PublishedAt = "2026-09-06",
                    ReadCount = 2310,
                    CoverImage = "/static/prototype/store-hostel.jpg",
                    Caption = "提前十分钟准备，入住更从容",
                    StoreId = ShanghaiStoreId.ToString(),
                    Sections = new object[]
                    {
                        new { Type = "paragraph", Text = "第一次预订民宿，最容易忽略的不是房间设施，而是入住流程。出发前花十分钟确认下面几件事，能省掉大部分现场沟通。" },
                        new { Type = "heading", Text = "01　确认入住时间与前台位置" },
                        new { Type = "paragraph", Text = "不同门店的入住时间可能不同。订单确认后，先在订单详情里核对入住时间、门店地址和联系电话，晚到要提前告知。" },
                        new { Type = "heading", Text = "02　带好证件，登记入住人信息" },
                        new { Type = "paragraph", Text = "入住人需要提供真实有效的身份证件。多人同行时，提前在订单里补全入住人信息，现场办理会更快。" },
                        new { Type = "heading", Text = "03　保存订单号和门店电话" },
                        new { Type = "paragraph", Text = "订单号是核验和售后最重要的凭证，门店电话则用于临时沟通。建议提前截图保存，避免网络不好时找不到信息。" }
                    },
                    Related = new object[]
                    {
                        new { Title = "早上好！从附近开始一段清爽舒心的秋日漫居旅程", Desc = "出行攻略 / 官方精选", Image = "/static/prototype/home-hero.jpg", ArticleId = "autumn-nearby" },
                        new { Title = "一张地图，发现城市里的安静角落", Desc = "附近门店与周末散步路线", Image = "/static/prototype/store-city.jpg", ArticleId = "quiet-corner-map" }
                    }
                }
            };
            var now = DateTime.UtcNow;
            foreach (var article in articles)
            {
                db.AdminManagedItems.Add(new AdminManagedItem
                {
                    Id = Guid.NewGuid(),
                    ResourceType = "articles",
                    DataJson = JsonSerializer.Serialize(article),
                    CreatedAt = now,
                    UpdatedAt = now
                });
            }
        }

        if (!await db.AdminManagedItems.AnyAsync(x => x.ResourceType == "notices"))
        {
            db.AdminManagedItems.Add(new AdminManagedItem
            {
                Id = Guid.NewGuid(),
                ResourceType = "notices",
                DataJson = JsonSerializer.Serialize(new
                {
                    Id = "notice-001",
                    Title = "平台公告",
                    Summary = "秋季连住活动已上线，指定门店连住两晚可享房费立减。",
                    PublishedAt = DateTime.UtcNow.AddDays(-2)
                }),
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            });
        }

        await SeedPageContentAsync(db);
    }

    /// <summary>
    /// 服务协议、隐私政策、联系客服等说明页面的默认文案。
    /// 小程序通过 GET /api/v1/pages/{key} 读取，管理端可覆盖 AdminManagedItems 中 pages:{key} 的 JSON。
    /// </summary>
    private static async Task SeedPageContentAsync(AppDbContext db)
    {
        const string updatedAt = "2026年09月30日";

        var rulePage = new PageContentItem
        {
            Key = "rule",
            Title = "规则与政策",
            Subtitle = "择居青旅服务条款",
            Kicker = "合规与数字隐私标准",
            Badge = "合规与数字隐私标准",
            Summary = "我们致力于守护您的旅途隐私与数据安全，为您提供透明、值得信赖的数字化入住体验。",
            Version = updatedAt,
            UpdatedAt = updatedAt,
            EffectiveAt = "2026年10月01日",
            Tabs =
            [
                new PageTab
                {
                    Key = "service",
                    Label = "服务协议",
                    Kicker = "择居青旅服务协议",
                    Title = "让每一次入住，都有清晰的规则和可预期的服务",
                    UpdatedAt = $"更新日期：{updatedAt}",
                    Blocks =
                    [
                        new PageBlock { Type = "paragraph", Text = "欢迎使用择居青旅小程序。使用门店浏览、房型预订、支付、入住、退款和客服等服务前，请阅读并理解本协议。完成登录、勾选同意或继续使用服务，视为你已阅读并同意本协议。" },
                        new PageBlock { Type = "heading", Text = "一、服务范围" },
                        new PageBlock { Type = "paragraph", Text = "平台提供多门店旅宿信息展示、房型预订、订单管理、支付退款申请、入住指引和官方客服入口。具体服务内容以页面实际展示和订单确认页为准。" },
                        new PageBlock { Type = "heading", Text = "二、预订与订单" },
                        new PageBlock { Type = "paragraph", Text = "你需要提供真实、准确的入住日期、入住人数和入住人信息。订单提交后，房型库存会在指定时间内锁定；未在规定时间完成支付的订单可能自动取消并释放库存。" },
                        new PageBlock { Type = "heading", Text = "三、入住与退订" },
                        new PageBlock { Type = "paragraph", Text = "入住时间、离店时间、身份核验、房间或床位分配以及退改规则由订单详情页和门店政策共同确定。申请退款后，平台会按照规则审核并更新退款状态。" },
                        new PageBlock { Type = "heading", Text = "四、用户行为" },
                        new PageBlock { Type = "paragraph", Text = "不得使用平台从事违法活动，不得冒用他人身份，不得恶意占用库存、重复提交订单或干扰平台正常运行。发生违规时，平台可以采取限制服务、取消订单等措施。" }
                    ]
                },
                new PageTab
                {
                    Key = "privacy",
                    Label = "隐私政策",
                    Kicker = "择居青旅隐私政策",
                    Title = "我们只为完成旅宿服务而使用必要信息",
                    UpdatedAt = $"更新日期：{updatedAt}",
                    Blocks =
                    [
                        new PageBlock { Type = "heading", Text = "一、我们收集的信息" },
                        new PageBlock { Type = "paragraph", Text = "为完成登录、下单、支付、入住核验和售后服务，我们可能处理微信身份、手机号、入住人姓名、证件信息、订单信息和必要的设备及日志信息。" },
                        new PageBlock { Type = "heading", Text = "二、位置信息的使用" },
                        new PageBlock { Type = "paragraph", Text = "获得授权后，位置信息仅用于附近门店排序、距离展示和地图导航入口。拒绝授权不会影响你浏览全部门店、预订房型和查看订单。" },
                        new PageBlock { Type = "heading", Text = "三、敏感信息保护" },
                        new PageBlock { Type = "paragraph", Text = "身份证等敏感信息会进行加密存储和页面脱敏，仅在订单履约、入住核验和相关售后场景中由经过授权的人员访问。" },
                        new PageBlock { Type = "heading", Text = "四、你的权利" },
                        new PageBlock { Type = "paragraph", Text = "你可以通过客服入口查询、更正或申请删除相关个人信息，也可以在微信设置中管理位置、手机号和订阅消息等授权。" }
                    ]
                },
                new PageTab
                {
                    Key = "sdk",
                    Label = "权限与SDK",
                    Kicker = "权限与第三方 SDK 说明",
                    Title = "每一项权限，都有明确的使用场景",
                    UpdatedAt = $"更新日期：{updatedAt}",
                    Permissions =
                    [
                        new PagePermission { Icon = "user", Title = "微信登录与手机号", Desc = "用于账号创建、身份识别和订单联系。", Required = true },
                        new PagePermission { Icon = "location", Title = "位置权限", Desc = "用于附近门店排序、距离展示和导航入口。", Required = false },
                        new PagePermission { Icon = "image", Title = "相册与相机", Desc = "用于客服举证或入住材料上传。", Required = false },
                        new PagePermission { Icon = "book", Title = "订阅消息", Desc = "用于发送订单状态、入住提醒和退款结果。", Required = false },
                        new PagePermission { Icon = "map", Title = "高德地图服务", Desc = "用于门店地图、地址解析和坐标能力。", Required = true }
                    ],
                    Blocks =
                    [
                        new PageBlock { Type = "permissions" },
                        new PageBlock { Type = "heading", Text = "第三方服务" },
                        new PageBlock { Type = "paragraph", Text = "地图与地址解析能力由高德开放平台提供，用于门店定位、地址标准化和距离计算。微信登录、支付、订阅消息和官方客服入口由微信相关能力提供。" },
                        new PageBlock { Type = "heading", Text = "授权管理" },
                        new PageBlock { Type = "paragraph", Text = "你可以根据页面提示选择是否授权可选权限。关闭可选权限后，相关功能可能无法提供，但不影响不依赖该权限的其他旅宿服务。" }
                    ]
                }
            ]
        };
        // 登录页的第三个勾选项《第三方服务与会员注册条款》单独占一个选项卡，
        // 内容同样由管理端「协议与条款」维护，小程序读 /pages/rule 时一并下发。
        rulePage.Tabs.Add(BuildMembershipTab(updatedAt));

        var authPrivacyPage = new PageContentItem
        {
            Key = "auth-privacy",
            Title = "欢迎使用择居青旅",
            Subtitle = "多门店快捷预订 · 智能客房管理",
            Badge = "安全合规保障",
            Intro = "为了向您提供门店浏览、精准定位、房源预订、微信支付及极速退款等核心服务，我们将依据合法、正当、必要的原则收集与使用您的相关信息。",
            UpdatedAt = updatedAt,
            Points =
            [
                new PageBullet { Index = 1, Title = "地理位置与多门店查找", Body = "仅在您明确授权后获取当前位置，用于智能推荐距离最近的直营门店及显示路线导航；若您拒绝授权，仍可手动切换城市。" },
                new PageBullet { Index = 2, Title = "入住人身份与预订信息", Body = "根据旅馆业实名管理要求，预订整套民宿或青年旅舍床位时需核验真实姓名、联系电话与身份证件号。" },
                new PageBullet { Index = 3, Title = "微信安全支付与退款结算", Body = "平台只记录订单编号与支付流水，不保存银行卡密码或敏感支付凭据。" },
                new PageBullet { Index = 4, Title = "您的权利与授权撤回", Body = "您可以在我的页面查看、更正个人资料或注销账户，撤回权限后我们将停止采集后续信息。" }
            ],
            Blocks =
            [
                new PageBlock { Type = "heading", Text = "位置权限原则" },
                new PageBlock { Type = "paragraph", Text = "定位仅用于附近门店排序，不是下单必填项。用户拒绝授权后仍可手动切换城市并浏览完整房源。" },
                new PageBlock { Type = "heading", Text = "入住人信息" },
                new PageBlock { Type = "paragraph", Text = "预订整套民宿或青年旅舍床位时需要核验真实姓名、联系电话和身份证件号，页面展示时默认脱敏。" },
                new PageBlock { Type = "heading", Text = "支付与退款" },
                new PageBlock { Type = "paragraph", Text = "交易通过微信官方支付完成，平台仅记录订单和支付流水，不保存银行卡密码。" }
            ]
        };

        var serviceContactPage = new PageContentItem
        {
            Key = "service-contact",
            Title = "需要帮助？我们随时在这里",
            Kicker = "择居青旅",
            Summary = "预订、改期、入住和退款问题，都可以从官方服务入口获得帮助。",
            Badge = "官方微信客服",
            ServiceHours = "工作日 09:00 - 22:00 在线，订单问题会优先处理",
            SupportText = "择居青旅官方客服：请在微信中搜索“择居青旅”进入客服会话。",
            Tags = ["订单变更", "入住咨询", "退款进度"],
            Notices =
            [
                "官方客服不会索要支付密码、短信验证码或完整身份证号码。",
                "退款、改期等操作以订单详情页展示的规则和状态为准。",
                "如需人工服务，请通过上方客服入口或门店前台电话联系。"
            ]
        };

        await SeedManagedItemsAsync(db, "pages:rule", [rulePage]);
        await SeedManagedItemsAsync(db, "pages:auth-privacy", [authPrivacyPage]);
        await SeedManagedItemsAsync(db, "pages:service-contact", [serviceContactPage]);
        // 已有库的 pages:rule 会整条跳过上面的种子写入，新增的选项卡需要单独补一次。
        await EnsurePageTabsAsync(db, "rule", rulePage);
    }

    /// <summary>
    /// 会员注册条款选项卡：说明会员注册条件、权益、第三方服务与违约责任。
    /// 与其它选项卡同一结构，管理端按 heading / paragraph 两类块编辑。
    /// </summary>
    private static PageTab BuildMembershipTab(string updatedAt) => new()
    {
        Key = "membership",
        Label = "会员注册条款",
        Kicker = "第三方服务与会员注册条款",
        Title = "注册会员前，请先了解这些服务与责任约定",
        UpdatedAt = $"更新日期：{updatedAt}",
        Blocks =
        [
            new PageBlock { Type = "paragraph", Text = "本条款适用于你在择居青旅小程序注册会员、使用会员权益以及使用平台接入的第三方服务的场景。完成勾选并继续登录，即表示你已阅读并同意本条款。" },
            new PageBlock { Type = "heading", Text = "一、会员注册与账号" },
            new PageBlock { Type = "paragraph", Text = "你可以通过微信授权登录注册会员。注册时需提供真实有效的手机号与昵称，并保证账号由本人使用。账号内的订单、权益和积分不可转让、出借或出售。" },
            new PageBlock { Type = "heading", Text = "二、会员权益" },
            new PageBlock { Type = "paragraph", Text = "会员可享受订单查询、入住提醒、优惠活动和积分累积等权益。具体权益范围、有效期和使用限制以活动页面和订单确认页展示为准，平台可根据运营情况调整并在调整前公示。" },
            new PageBlock { Type = "heading", Text = "三、第三方服务说明" },
            new PageBlock { Type = "paragraph", Text = "平台接入微信登录、微信支付、订阅消息和高德地图等第三方服务，用于身份识别、支付结算、订单通知和门店定位。第三方服务由对应提供方独立运营，其个人信息处理规则以其官方说明为准。" },
            new PageBlock { Type = "heading", Text = "四、会员义务与违约处理" },
            new PageBlock { Type = "paragraph", Text = "你应遵守法律法规和平台规则，不得利用会员身份恶意刷单、倒卖房源、冒用他人信息或干扰平台正常运行。发生违规时，平台可采取限制会员权益、取消订单、暂停或终止账号等措施。" },
            new PageBlock { Type = "heading", Text = "五、条款变更与终止" },
            new PageBlock { Type = "paragraph", Text = "平台可根据法律法规和业务变化更新本条款，更新后会在小程序内公示。若你不同意变更内容，可以停止使用会员服务并申请注销账号；继续使用视为接受更新后的条款。" }
        ]
    };

    /// <summary>
    /// 老数据库里 pages:{key} 已存在时，种子逻辑会整条跳过。
    /// 这里只补齐新增的选项卡，不动管理端已经改过的文案与排序。
    /// </summary>
    private static async Task EnsurePageTabsAsync(
        AppDbContext db,
        string pageKey,
        PageContentItem template)
    {
        var item = await db.AdminManagedItems
            .Where(x => x.ResourceType == $"pages:{pageKey}")
            .OrderByDescending(x => x.UpdatedAt)
            .FirstOrDefaultAsync();
        if (item is null || string.IsNullOrWhiteSpace(item.DataJson))
        {
            return;
        }

        PageContentItem? page;
        try
        {
            page = JsonSerializer.Deserialize<PageContentItem>(item.DataJson, WebJsonOptions);
        }
        catch (JsonException)
        {
            // 历史数据格式异常时不强行覆盖，留给管理端重新保存。
            return;
        }
        if (page is null)
        {
            return;
        }
        page.Tabs ??= [];

        var added = false;
        foreach (var tab in template.Tabs)
        {
            if (page.Tabs.Any(x => string.Equals(x.Key, tab.Key, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            page.Tabs.Add(tab);
            added = true;
        }
        if (!added)
        {
            return;
        }

        item.DataJson = JsonSerializer.Serialize(page, WebJsonOptions);
        item.UpdatedAt = DateTime.UtcNow;
    }

    /// <summary>
    /// 老库里仍然保存着早期占位品牌「TCPMS 智选旅宿」，协议页也还带着已下线的「要点卡片」模块。
    /// 启动时就地清理一次：品牌统一为「择居青旅」，卡片模块从正文里移除。
    /// 清理后数据里不再含旧品牌，后续启动不会重复改写管理端新编辑的内容。
    /// </summary>
    private static async Task NormalizeLegacyContentAsync(AppDbContext db)
    {
        var resourceTypes = new[] { "pages:rule", "pages:auth-privacy", "pages:service-contact", "articles" };
        var items = await db.AdminManagedItems
            .Where(x => resourceTypes.Contains(x.ResourceType))
            .ToListAsync();

        var changed = false;
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.DataJson))
            {
                continue;
            }

            JsonNode? node;
            try
            {
                node = JsonNode.Parse(item.DataJson);
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                // 结构异常的数据留给管理端处理，不在启动阶段强改。
                continue;
            }
            if (node is null)
            {
                continue;
            }

            var before = node.ToJsonString(WebJsonOptions);
            ReplaceLegacyBrand(node);
            if (string.Equals(item.ResourceType, "pages:rule", StringComparison.OrdinalIgnoreCase))
            {
                RemoveHighlightModules(node);
            }
            var after = node.ToJsonString(WebJsonOptions);
            if (string.Equals(before, after, StringComparison.Ordinal))
            {
                continue;
            }

            item.DataJson = after;
            item.UpdatedAt = DateTime.UtcNow;
            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync();
        }
    }

    private static void ReplaceLegacyBrand(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var property in obj.ToList())
                {
                    if (property.Value is JsonValue value && value.TryGetValue<string>(out var text))
                    {
                        var replaced = ReplaceLegacyBrandText(text);
                        if (!string.Equals(replaced, text, StringComparison.Ordinal))
                        {
                            obj[property.Key] = JsonValue.Create(replaced);
                        }
                    }
                    else
                    {
                        ReplaceLegacyBrand(property.Value);
                    }
                }
                break;
            case JsonArray array:
                foreach (var child in array)
                {
                    ReplaceLegacyBrand(child);
                }
                break;
        }
    }

    private static string ReplaceLegacyBrandText(string text)
    {
        if (!text.Contains("TCPMS", StringComparison.Ordinal) &&
            !text.Contains("欢迎使用 择居青旅", StringComparison.Ordinal))
        {
            return text;
        }

        // 先处理带固定后缀的组合词，避免只替换品牌名后留下“择居青旅 客服团队”这类多余空格。
        return text
            .Replace("TCPMS 智选旅宿", "择居青旅", StringComparison.Ordinal)
            .Replace("TCPMS智选旅宿", "择居青旅", StringComparison.Ordinal)
            .Replace("TCPMS 智选生活局", "择居青旅生活局", StringComparison.Ordinal)
            .Replace("TCPMS 客服团队", "择居青旅客服团队", StringComparison.Ordinal)
            .Replace("TCPMS 内容团队", "择居青旅内容团队", StringComparison.Ordinal)
            .Replace("TCPMS ", "择居青旅", StringComparison.Ordinal)
            .Replace("TCPMS", "择居青旅", StringComparison.Ordinal)
            .Replace("欢迎使用 择居青旅", "欢迎使用择居青旅", StringComparison.Ordinal);
    }

    /// <summary>
    /// 移除协议页里的 highlights 正文块及对应的数据数组，
    /// 顺手删掉只为引出卡片而存在的「核心隐私与合规摘要」小标题。
    /// </summary>
    private static void RemoveHighlightModules(JsonNode node)
    {
        if (node is not JsonObject page || page["tabs"] is not JsonArray tabs)
        {
            return;
        }

        foreach (var tab in tabs.OfType<JsonObject>())
        {
            if (tab["blocks"] is JsonArray blocks)
            {
                for (var index = blocks.Count - 1; index >= 0; index--)
                {
                    if (blocks[index] is not JsonObject block ||
                        !string.Equals(block["type"]?.GetValue<string>(), "highlights", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    blocks.RemoveAt(index);
                    if (index > 0 &&
                        blocks[index - 1] is JsonObject previous &&
                        string.Equals(previous["type"]?.GetValue<string>(), "heading", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(previous["text"]?.GetValue<string>(), "核心隐私与合规摘要", StringComparison.Ordinal))
                    {
                        blocks.RemoveAt(index - 1);
                    }
                }
            }
            tab.Remove("highlights");
        }
    }

    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    private static async Task SeedManagedItemsAsync(
        AppDbContext db,
        string resourceType,
        IEnumerable<object> items)
    {
        if (await db.AdminManagedItems.AnyAsync(x => x.ResourceType == resourceType))
        {
            return;
        }

        var now = DateTime.UtcNow;
        foreach (var item in items)
        {
            db.AdminManagedItems.Add(new AdminManagedItem
            {
                Id = Guid.NewGuid(),
                ResourceType = resourceType,
                DataJson = JsonSerializer.Serialize(item),
                CreatedAt = now,
                UpdatedAt = now
            });
        }
    }

    /// <summary>
    /// 按名称补齐字典项，保留管理端已修改的排序、颜色、状态和自定义项。
    /// </summary>
    private static async Task EnsureManagedItemsAsync(
        AppDbContext db,
        string resourceType,
        IEnumerable<object> items)
    {
        var existing = await db.AdminManagedItems
            .Where(x => x.ResourceType == resourceType)
            .ToListAsync();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in existing)
        {
            var name = ReadManagedItemName(item.DataJson);
            if (!string.IsNullOrWhiteSpace(name))
            {
                names.Add(name.Trim());
            }
        }

        var now = DateTime.UtcNow;
        foreach (var item in items)
        {
            var json = JsonSerializer.Serialize(item);
            var name = ReadManagedItemName(json);
            if (string.IsNullOrWhiteSpace(name) || !names.Add(name.Trim()))
            {
                continue;
            }

            db.AdminManagedItems.Add(new AdminManagedItem
            {
                Id = Guid.NewGuid(),
                ResourceType = resourceType,
                DataJson = json,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
    }

    private static string? ReadManagedItemName(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("name", out var name) ? name.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static async Task SeedSubscriptionTemplatesAsync(AppDbContext db)
    {
        var templateDefinitions = new[]
        {
            new
            {
                Identifier = "miniprogram_order_success",
                Name = "预定民宿成功",
                TemplateId = "demo_miniprogram_order_success",
                Parameters = new[]
                {
                    new SubscriptionTemplateParameter("民宿名称", "thing6", "shop_name"),
                    new SubscriptionTemplateParameter("民宿地址", "thing7", "shop_address"),
                    new SubscriptionTemplateParameter("入离日期", "thing8", "start_end_date"),
                    new SubscriptionTemplateParameter("住宿姓名", "thing9", "username"),
                    new SubscriptionTemplateParameter("房型名称", "thing13", "room_name")
                }
            },
            new
            {
                Identifier = "miniprogram_cancel",
                Name = "预订取消成功通知",
                TemplateId = "demo_miniprogram_cancel",
                Parameters = new[]
                {
                    new SubscriptionTemplateParameter("订单单号", "character_string8", "order_sn"),
                    new SubscriptionTemplateParameter("酒店名称", "thing1", "shop_name"),
                    new SubscriptionTemplateParameter("入住户型", "thing7", "room_name"),
                    new SubscriptionTemplateParameter("入住日期", "date3", "start_date")
                }
            },
            new
            {
                Identifier = "miniprogram_leave_alert",
                Name = "客人退房提醒",
                TemplateId = "demo_miniprogram_leave_alert",
                Parameters = new[]
                {
                    new SubscriptionTemplateParameter("民宿名称", "thing1", "shop_name"),
                    new SubscriptionTemplateParameter("入住人", "name3", "username"),
                    new SubscriptionTemplateParameter("入住日期", "date4", "start_date"),
                    new SubscriptionTemplateParameter("到期日期", "time7", "end_date")
                }
            },
            new
            {
                Identifier = "miniprogram_enter_alert",
                Name = "预订入住提醒",
                TemplateId = "demo_miniprogram_enter_alert",
                Parameters = new[]
                {
                    new SubscriptionTemplateParameter("民宿名称", "thing1", "shop_name"),
                    new SubscriptionTemplateParameter("入住时间", "time5", "start_time"),
                    new SubscriptionTemplateParameter("备注", "thing4", "enter_remark")
                }
            },
            new
            {
                Identifier = "miniprogram_withdraw_success",
                Name = "提现审核通过",
                TemplateId = "demo_miniprogram_withdraw_success",
                Parameters = new[]
                {
                    new SubscriptionTemplateParameter("申请时间", "time1", "createtime"),
                    new SubscriptionTemplateParameter("提现金额", "amount3", "money"),
                    new SubscriptionTemplateParameter("处理时间", "time2", "checktime"),
                    new SubscriptionTemplateParameter("提现状态", "phrase4", "state"),
                    new SubscriptionTemplateParameter("备注", "thing5", "reason")
                }
            }
        };

        var existing = await db.SubscriptionTemplates.ToDictionaryAsync(x => x.Identifier);
        var now = DateTime.UtcNow;
        foreach (var definition in templateDefinitions)
        {
            if (existing.ContainsKey(definition.Identifier))
            {
                continue;
            }

            db.SubscriptionTemplates.Add(new MiniProgramSubscriptionTemplate
            {
                Id = Guid.NewGuid(),
                Type = "MiniProgramSubscriptionMessage",
                Identifier = definition.Identifier,
                Name = definition.Name,
                TemplateId = definition.TemplateId,
                ParametersJson = JsonSerializer.Serialize(definition.Parameters),
                IsEnabled = true,
                CreatedAt = now,
                UpdatedAt = now
            });
        }
    }

    private static async Task SeedRegionsAsync(AppDbContext db)
    {
        var existing = await db.Regions.ToDictionaryAsync(x => x.Code);
        foreach (var seed in RegionSeedData.GetRegions())
        {
            if (!existing.TryGetValue(seed.Code, out var region))
            {
                region = new Region
                {
                    Code = seed.Code,
                    ParentCode = seed.ParentCode,
                    Name = seed.Name,
                    ShortName = ToShortName(seed.Name),
                    FullName = seed.FullName,
                    Level = seed.Level,
                    Initial = seed.Initial,
                    IsEnabled = true,
                    SortOrder = seed.SortOrder
                };
                db.Regions.Add(region);
                existing.Add(region.Code, region);
                continue;
            }

            // Keep editable flags such as hot/hidden intact while allowing a later
            // seed refresh to correct names, hierarchy, initials and ordering.
            region.ParentCode = seed.ParentCode;
            region.Name = seed.Name;
            region.ShortName = ToShortName(seed.Name);
            region.FullName = seed.FullName;
            region.Level = seed.Level;
            region.Initial = seed.Initial;
            region.SortOrder = seed.SortOrder;
            region.UpdatedAt = DateTime.UtcNow;
        }
    }

    private static string ToShortName(string name)
    {
        var suffixes = new[]
        {
            "特别行政区",
            "维吾尔自治区",
            "壮族自治区",
            "回族自治区",
            "自治区",
            "自治州",
            "自治县",
            "省",
            "市辖区",
            "市",
            "区",
            "县",
            "旗"
        };

        foreach (var suffix in suffixes)
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal) &&
                name.Length > suffix.Length)
            {
                return name[..^suffix.Length];
            }
        }

        return name;
    }
}
