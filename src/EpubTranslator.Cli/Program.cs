using System;
using System.CommandLine;
using System.CommandLine.Invocation;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using EpubTranslator.Core;
using EpubTranslator.Core.Caching;
using EpubTranslator.Core.RateLimiting;
using EpubTranslator.Core.Translation;
using Microsoft.Extensions.Logging;

namespace EpubTranslator.Cli
{
    /// <summary>
    /// Entry point. Parses arguments, wires up the Gemini translator + cache,
    /// and runs a resumable ePub translation.
    /// </summary>
    public static class Program
    {
        private const string ApiKeyEnvVar = "GEMINI_API_KEY";

        public static async Task<int> Main(string[] args)
        {
            var inputOption = new Option<FileInfo>(
                new[] { "--input", "-i" },
                "Path to the source ePub file.") { IsRequired = true };

            var toOption = new Option<string>(
                new[] { "--to", "-t" },
                "Target language (name or code, e.g. \"French\" or \"fr\").") { IsRequired = true };

            var fromOption = new Option<string?>(
                new[] { "--from", "-f" },
                () => null,
                "Source language. Omit to auto-detect.");

            var outputOption = new Option<FileInfo?>(
                new[] { "--output", "-o" },
                () => null,
                "Output ePub path. Defaults to <input>.<to>.epub next to the input.");

            var apiKeyOption = new Option<string?>(
                "--api-key",
                () => null,
                $"Gemini API key. Falls back to the {ApiKeyEnvVar} environment variable.");

            var modelOption = new Option<string>(
                "--model",
                () => "gemini-3.5-flash-lite",
                "Gemini model id. Prefer a \"flash-lite\" model: on the free tier the "
                    + "full \"flash\" models cap out at a couple of dozen requests per day.");

            var rpmOption = new Option<double>(
                "--rpm",
                () => 15,
                "Max requests per minute (paces requests under the free-tier limit). 0 disables throttling.");

            var cacheOption = new Option<FileInfo?>(
                "--cache",
                () => null,
                "Checkpoint/cache file. Defaults to <output>.cache.json. Enables resuming.");

            var maxCharsOption = new Option<int>(
                "--max-chars",
                () => 4000,
                "Max characters of source text per request.");

            var maxItemsOption = new Option<int>(
                "--max-items",
                () => 80,
                "Max fragments per request.");

            var verboseOption = new Option<bool>(
                new[] { "--verbose", "-v" },
                () => false,
                "Verbose logging.");

            var root = new RootCommand(
                "Translate an ePub into another language, producing a new ePub. " +
                "Structure and images are preserved; only text is translated. " +
                "Runs are resumable and cached, so interrupted or rate-limited books can be re-run.")
            {
                inputOption, toOption, fromOption, outputOption, apiKeyOption,
                modelOption, rpmOption, cacheOption, maxCharsOption, maxItemsOption, verboseOption
            };

            root.SetHandler(async (InvocationContext context) =>
            {
                var parse = context.ParseResult;
                var settings = new CliSettings
                {
                    Input = parse.GetValueForOption(inputOption)!,
                    To = parse.GetValueForOption(toOption)!,
                    From = parse.GetValueForOption(fromOption),
                    Output = parse.GetValueForOption(outputOption),
                    ApiKey = parse.GetValueForOption(apiKeyOption),
                    Model = parse.GetValueForOption(modelOption)!,
                    Rpm = parse.GetValueForOption(rpmOption),
                    Cache = parse.GetValueForOption(cacheOption),
                    MaxChars = parse.GetValueForOption(maxCharsOption),
                    MaxItems = parse.GetValueForOption(maxItemsOption),
                    Verbose = parse.GetValueForOption(verboseOption)
                };

                context.ExitCode = await RunAsync(settings, context.GetCancellationToken()).ConfigureAwait(false);
            });

            return await root.InvokeAsync(args).ConfigureAwait(false);
        }

        private static async Task<int> RunAsync(CliSettings settings, CancellationToken cancellationToken)
        {
            if (!settings.Input.Exists)
            {
                Console.Error.WriteLine($"Input file not found: {settings.Input.FullName}");
                return 2;
            }

            var apiKey = settings.ApiKey ?? Environment.GetEnvironmentVariable(ApiKeyEnvVar);
            if (string.IsNullOrWhiteSpace(apiKey))
            {
                Console.Error.WriteLine(
                    $"No API key. Pass --api-key or set the {ApiKeyEnvVar} environment variable.\n" +
                    "Get a free key at https://aistudio.google.com/apikey");
                return 2;
            }

            var outputPath = settings.Output?.FullName ?? DeriveOutputPath(settings.Input.FullName, settings.To);
            var cachePath = settings.Cache?.FullName ?? outputPath + ".cache.json";

            using (var loggerFactory = LoggerFactory.Create(builder =>
            {
                builder.AddSimpleConsole(o => { o.SingleLine = true; o.TimestampFormat = null; });
                builder.SetMinimumLevel(settings.Verbose ? LogLevel.Debug : LogLevel.Information);
            }))
            using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) })
            {
                var rateLimiter = new MinIntervalRateLimiter(settings.Rpm);
                var translatorOptions = new GeminiTranslatorOptions
                {
                    ApiKey = apiKey!,
                    Model = settings.Model
                };

                var translator = new GeminiTranslator(
                    http, rateLimiter, translatorOptions,
                    loggerFactory.CreateLogger<GeminiTranslator>());

                var cache = JsonFileTranslationCache.Open(cachePath);
                var service = new EpubTranslationService(
                    translator, cache, loggerFactory.CreateLogger<EpubTranslationService>());

                var options = new TranslationOptions
                {
                    TargetLanguage = settings.To,
                    SourceLanguage = settings.From,
                    CachePath = cachePath,
                    MaxCharsPerBatch = settings.MaxChars,
                    MaxItemsPerBatch = settings.MaxItems
                };

                Console.WriteLine($"Translating \"{settings.Input.Name}\" -> {settings.To} using {settings.Model}");
                if (cache.Count > 0)
                {
                    Console.WriteLine($"Resuming: {cache.Count} fragments already cached.");
                }

                try
                {
                    var summary = await service
                        .TranslateAsync(settings.Input.FullName, outputPath, options, new ConsoleProgress(), cancellationToken)
                        .ConfigureAwait(false);

                    Console.WriteLine();
                    Console.WriteLine("Done.");
                    Console.WriteLine($"  Documents:        {summary.Documents}");
                    Console.WriteLine($"  Fragments:        {summary.TotalSegments}");
                    Console.WriteLine($"  Translated now:   {summary.TranslatedByBackend}");
                    Console.WriteLine($"  From cache:       {summary.ServedFromCache}");
                    if (summary.KeptUntranslated > 0)
                    {
                        Console.WriteLine($"  Kept as-is:       {summary.KeptUntranslated}");
                    }

                    Console.WriteLine($"  Output:           {outputPath}");
                    return 0;
                }
                catch (OperationCanceledException)
                {
                    Console.Error.WriteLine();
                    Console.Error.WriteLine("Interrupted. Progress is saved — re-run the same command to resume.");
                    return 130;
                }
                catch (TranslationException ex)
                {
                    Console.Error.WriteLine();
                    Console.Error.WriteLine($"Translation backend error: {ex.Message}");
                    Console.Error.WriteLine(
                        "Progress is saved. This is often a rate/quota limit — wait and re-run to resume.");
                    return 3;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"Error: {ex.Message}");
                    return 1;
                }
            }
        }

        private static string DeriveOutputPath(string inputPath, string targetLanguage)
        {
            var directory = Path.GetDirectoryName(inputPath) ?? ".";
            var stem = Path.GetFileNameWithoutExtension(inputPath);
            var tag = Sanitize(targetLanguage);
            return Path.Combine(directory, $"{stem}.{tag}.epub");
        }

        private static string Sanitize(string value)
        {
            var chars = value.Trim().ToLowerInvariant().ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (!char.IsLetterOrDigit(chars[i]))
                {
                    chars[i] = '-';
                }
            }

            return new string(chars);
        }

        private sealed class CliSettings
        {
            public FileInfo Input { get; set; } = null!;
            public string To { get; set; } = string.Empty;
            public string? From { get; set; }
            public FileInfo? Output { get; set; }
            public string? ApiKey { get; set; }
            public string Model { get; set; } = string.Empty;
            public double Rpm { get; set; }
            public FileInfo? Cache { get; set; }
            public int MaxChars { get; set; }
            public int MaxItems { get; set; }
            public bool Verbose { get; set; }
        }
    }
}
