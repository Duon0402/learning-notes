// Buổi 37: MongoDB đọc / ghi cơ bản — so với PostgreSQL + jsonb ở buổi 34 (mục 15)
// Cần: docker run -d --name lab37-mongo -p 27017:27017 mongo:8
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using MongoDB.Driver;
using System.Diagnostics;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var client = new MongoClient("mongodb://localhost:27017");
var db = client.GetDatabase("lab37");
await db.DropCollectionAsync("events");   // chạy lại được nhiều lần

// "Bảng" của Mongo là collection; không cần tạo trước, không có schema
var raw = db.GetCollection<BsonDocument>("events");

// ---------- 1. Ghi: 30.000 document, 3 "hình dạng" attrs như bảng events ở buổi 34 ----------
var titles = new[] { "Concert", "Hội thảo", "Lễ hội", "Triển lãm", "Workshop" };
var cities = new[] { "Hà Nội", "TP.HCM", "Đà Nẵng", "Huế", "Cần Thơ" };
var docs = Enumerable.Range(1, 30000).Select(g => new BsonDocument
{
    { "title", $"{titles[g % 5]} #{g}" },
    { "city", cities[g % 5] },
    { "sold", 0 },
    { "attrs", (g % 3) switch
        {
            0 => new BsonDocument { { "genre", "rock" }, { "ageLimit", 18 } },
            1 => new BsonDocument { { "speakers", new BsonArray { "An", "Bình" } }, { "online", true } },
            _ => new BsonDocument { { "foodStalls", g % 50 } }
        } }
});

var sw = Stopwatch.StartNew();
await raw.InsertManyAsync(docs);
Console.WriteLine($"Insert 30.000 document: {sw.ElapsedMilliseconds} ms");

// ---------- 2. Đọc bằng filter ----------
var filterRock = Builders<BsonDocument>.Filter.Eq("attrs.genre", "rock");
var rockCount = await raw.CountDocumentsAsync(filterRock);
Console.WriteLine($"Documents with genre = rock: {rockCount}");

var filterAgeLimit = Builders<BsonDocument>.Filter.Eq("attrs.agelimit", 18);
var ageLimitCount = await raw.CountDocumentsAsync(filterAgeLimit);
Console.WriteLine($"Documents with attrs.agelimit = 18: {ageLimitCount}");

var one = await raw.Find(filterRock).FirstAsync();
Console.WriteLine(one.ToJson());

// ---------- 3. Schema lúc đọc: ghi dữ liệu sai kiểu, đọc bằng class có kiểu ----------
await raw.InsertOneAsync(new BsonDocument
{
    { "title", "Rock đêm khuya" }, { "city", "Hà Nội" }, { "sold", 0 },
    { "attrs", new BsonDocument { { "genre", "rock" }, { "ageLimit", "mười tám" } } }
});
Console.WriteLine("Insert ageLimit = \"mười tám\": OK");

var typed = db.GetCollection<EventDoc>("events");
var hueEvents = await typed.Find(x => x.City == "Huế").Limit(2).ToListAsync();
Console.WriteLine($"Số document tại Huế: {hueEvents.Count}");
Console.WriteLine($"Genre: {hueEvents.FirstOrDefault()?.Attrs?.Genre}");
try
{
    var rockEvent = await typed
    .Find(e => e.Title == "Rock đêm khuya")
    .FirstOrDefaultAsync();

    Console.WriteLine($"AgeLimit: {rockEvent?.Attrs?.AgeLimit}");
}
catch (Exception ex)
{
    Console.WriteLine($"Đọc bằng class: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
}

// ---------- 4. Cập nhật nguyên tử ----------

var byId = Builders<BsonDocument>.Filter.Eq("_id", one["_id"]);
var result = await raw.UpdateOneAsync(byId, Builders<BsonDocument>.Update.Inc("sold", 2));
Console.WriteLine($"Matched {result.MatchedCount}, Modified {result.ModifiedCount}");

// _id không tồn tại: không lỗi, chỉ MatchedCount = 0 → code phải tự kiểm
var missing = Builders<BsonDocument>.Filter.Eq("_id", ObjectId.GenerateNewId());
var missingResult = await raw.UpdateOneAsync(missing, Builders<BsonDocument>.Update.Inc("sold", 2));
Console.WriteLine($"_id không tồn tại: Matched {missingResult.MatchedCount}, Modified {missingResult.ModifiedCount}");

var tasks = Enumerable.Range(0, 100)
    .Select(_ => raw.UpdateOneAsync(byId, Builders<BsonDocument>.Update.Inc("sold", 1)));
await Task.WhenAll(tasks);
var after = await raw.Find(byId).FirstAsync();
Console.WriteLine($"sold sau 100 lệnh song song: {after["sold"]}");

// ---------- 5. Transaction (đã viết sẵn) ----------
try
{
    using var session = await client.StartSessionAsync();
    session.StartTransaction();
    await raw.InsertOneAsync(session, new BsonDocument("title", "tx"));
    await session.CommitTransactionAsync();
    Console.WriteLine("Transaction: OK");
}
catch (Exception ex)
{
    Console.WriteLine($"Transaction: {ex.GetType().Name}: {ex.Message.Split('\n')[0]}");
}

// Class ánh xạ document — chỉ khai báo field cần đọc, field thừa bỏ qua
[BsonIgnoreExtraElements]
public class EventDoc
{
    public ObjectId Id { get; set; }
    [BsonElement("title")] public string Title { get; set; } = "";
    [BsonElement("city")] public string City { get; set; } = "";
    [BsonElement("attrs")] public EventAttrs? Attrs { get; set; }
}

[BsonIgnoreExtraElements]
public class EventAttrs
{
    [BsonElement("genre")] public string? Genre { get; set; }
    [BsonElement("ageLimit")] public int? AgeLimit { get; set; }
}
