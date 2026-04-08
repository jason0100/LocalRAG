using QdrantRAGDemo;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.VectorData;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Connectors.Ollama;
using Microsoft.SemanticKernel.Connectors.Qdrant;
using Microsoft.SemanticKernel.Embeddings;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using System.Security.Cryptography;
using System.Text;
using UglyToad.PdfPig;
using DocumentFormat.OpenXml.Packaging;
using Microsoft.AspNetCore.Mvc;

#pragma warning disable SKEXP0070

var builder = WebApplication.CreateBuilder(args);

// ----------------------------
// 1. 設定
// ----------------------------
string qdrantUrl = "http://localhost:6334";
string ollamaUrl = "http://localhost:11434";
string embedModel = "nomic-embed-text";
string chatModel = "llama3.2:3b"; // 模型已切換為 llama3.2:3b
string collectionName = "FactoryKnowledgeBase";

// ----------------------------
// 2. 建立 Kernel
// ----------------------------
#pragma warning disable SKEXP0070
// 建立一個延長 Timeout 時間的 HttpClient，避免本地模型思考太久超過預設 100 秒限制被強制打斷
var httpClient = new HttpClient
{
    BaseAddress = new Uri(ollamaUrl),
    Timeout = TimeSpan.FromMinutes(10)
};

var embedClient = new OllamaSharp.OllamaApiClient(httpClient);
embedClient.SelectedModel = embedModel;

var chatClient = new OllamaSharp.OllamaApiClient(httpClient);
chatClient.SelectedModel = chatModel;

builder.Services.AddSingleton<ITextEmbeddingGenerationService>(sp => 
    (ITextEmbeddingGenerationService)embedClient.AsEmbeddingGenerationService());

builder.Services.AddSingleton<IChatCompletionService>(sp => 
    chatClient.AsChatCompletionService());

builder.Services.AddSingleton<QdrantClient>(sp => new QdrantClient(new Uri(qdrantUrl)));
builder.Services.AddSingleton<QdrantVectorStore>(sp => new QdrantVectorStore(sp.GetRequiredService<QdrantClient>(), ownsClient: false));

// 開放所有 CORS 以及靜態檔案支援
builder.Services.AddCors();

builder.WebHost.UseUrls("http://localhost:5123");

var app = builder.Build();

app.UseCors(policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
app.UseStaticFiles(); // 讀取 wwwroot 下的入口與靜態檔案

// 在啟動時初始化 Collection
using (var scope = app.Services.CreateScope())
{
    var vectorStore = scope.ServiceProvider.GetRequiredService<QdrantVectorStore>();
    var qdrantClient = scope.ServiceProvider.GetRequiredService<QdrantClient>();
    var collection = vectorStore.GetCollection<Guid, FactoryDoc>(collectionName);

    var collections = await qdrantClient.ListCollectionsAsync();
    if (!collections.Contains(collectionName))
    {
        await qdrantClient.CreateCollectionAsync(
            collectionName: collectionName,
            vectorsConfig: new VectorParams { Size = 768, Distance = Distance.Cosine }
        );
        Console.WriteLine("Collection created.");
    }
}

string GetHash(string text)
{
    using var sha = SHA256.Create();
    var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(text));
    return Convert.ToHexString(bytes).Substring(0, 32);
}

// ----------------------------
// API: 上傳文件並解析 (PDF / DOCX)
// ----------------------------
app.MapPost("/api/upload", async (HttpRequest request, ITextEmbeddingGenerationService embeddingService, QdrantVectorStore vectorStore) =>
{
    if (!request.HasFormContentType || request.Form.Files.Count == 0)
        return Results.BadRequest("沒有選擇任何檔案。");

    var collection = vectorStore.GetCollection<Guid, FactoryDoc>(collectionName);
    var records = new List<FactoryDoc>();

    foreach (var file in request.Form.Files)
    {
        string text = "";
        using var stream = file.OpenReadStream();

        try
        {
            if (file.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            {
                text = DocumentParser.ParsePdf(stream);
            }
            else if (file.FileName.EndsWith(".docx", StringComparison.OrdinalIgnoreCase))
            {
                text = DocumentParser.ParseDocx(stream);
            }
            else
            {
                return Results.BadRequest($"不支援的檔案格式: {file.FileName}");
            }
        }
        catch (Exception ex)
        {
            return Results.Problem($"解析 {file.FileName} 失敗: {ex.Message}");
        }

        if (string.IsNullOrWhiteSpace(text)) continue;

        // 簡單的分段邏輯: 根據換行符號分塊
        var chunks = text.Split(new[] { "\n\n", "\r\n\r\n" }, StringSplitOptions.RemoveEmptyEntries)
                         .Select(c => c.Trim())
                         .Where(c => c.Length > 20).ToList();

        if (!chunks.Any()) chunks.Add(text.Trim());

        foreach (var chunk in chunks)
        {
            // 在段落前面加上檔案名稱幫助辨識
            var chunkText = $"[{file.FileName}] {chunk}";
            var embedding = await embeddingService.GenerateEmbeddingAsync(chunkText);
            var hash = GetHash(chunkText);

            records.Add(new FactoryDoc
            {
                Id = Guid.Parse(hash),
                Text = chunkText,
                Embedding = embedding
            });
        }
    }

    if (records.Count > 0)
    {
        await collection.UpsertAsync(records);
    }

    return Results.Ok(new { message = $"成功處理並向量化 {request.Form.Files.Count} 個檔案，共 {records.Count} 個段落進入知識庫。" });
});

// ----------------------------
// API: 對話問答
// ----------------------------
app.MapPost("/api/chat", async ([FromBody] ChatRequest req, ITextEmbeddingGenerationService embeddingService, QdrantVectorStore vectorStore, IChatCompletionService chat) =>
{
    if (string.IsNullOrWhiteSpace(req.Question))
        return Results.BadRequest("問題不能為空。");

    var collection = vectorStore.GetCollection<Guid, FactoryDoc>(collectionName);
    var queryVector = await embeddingService.GenerateEmbeddingAsync(req.Question);

    // 找出最相關的兩筆知識
    var results = collection.SearchAsync(queryVector, top: 2);

    var contextBuilder = new StringBuilder();
    await foreach (var result in results)
    {
        contextBuilder.AppendLine(result.Record.Text);
    }

    string context = contextBuilder.ToString();

    string prompt = $"""
    你是專業的知識助手。

    參考以下提供的知識庫內容來回答問題：
    如果知識庫沒有相關資訊，請誠實告知「未能從上傳的文件中找到相關資訊」，不要胡亂瞎編。

    【參考知識】
    {context}

    【使用者問題】
    {req.Question}

    請根據上述知識回答：
    """;

    var answer = await chat.GetChatMessageContentAsync(prompt);

    return Results.Ok(new
    {
        answer = answer.Content,
        contextUsed = context
    });
});

app.MapFallbackToFile("index.html");

app.Run();

// ----------------------------
// Data Models
// ----------------------------
public class ChatRequest
{
    public string Question { get; set; } = "";
}

public class FactoryDoc
{
    [VectorStoreKey]
    public Guid Id { get; set; }

    [VectorStoreData]
    public string Text { get; set; } = "";

    [VectorStoreVector(768)]
    public ReadOnlyMemory<float> Embedding { get; set; }
}