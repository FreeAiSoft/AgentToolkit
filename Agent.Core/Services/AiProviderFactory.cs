using System;
using Agent.Core.Contracts;
using Agent.Core.Models;
using Agent.Core.Providers;
using Agent.Core.Services;

namespace Agent.Core.Services
{
    /// <summary>
    /// The single supported entry point for creating an <see cref="IAiProvider"/> from
    /// <see cref="SettingsData"/>. Hosts pass only settings and receive a ready provider. The
    /// concrete providers (<c>OpenAiCompatibleProvider</c>, <c>AnthropicProvider</c>,
    /// <c>StubAiProvider</c>) and their option types are internal implementation details and are
    /// not part of the public surface. This API is stable: hosts must not write their own provider
    /// factories, subclass the concrete providers, or construct provider options manually.
    /// </summary>
    public static class AiProviderFactory
    {
        /// <summary>
        /// Creates the configured provider (OpenAI-compatible, Anthropic or the offline stub) by
        /// routing on <see cref="AiProviderId"/>. When a required API key is missing an offline
        /// <see cref="IAiProvider"/> stub is returned, so callers always obtain a usable instance.
        /// </summary>
        public static IAiProvider Create(SettingsData settings)
        {
            var providerId = AiProviderId.Normalize(settings?.ProviderId);
            var spec = AiProviderCatalog.Find(providerId) ?? AiProviderCatalog.Find(AiProviderId.OpenAi);
            var apiKey = (settings?.ApiKey ?? "").Trim();

            if (spec != null && spec.Protocol == AiProviderProtocol.Anthropic)
            {
                if (string.IsNullOrWhiteSpace(apiKey) && spec.RequiresApiKey)
                    return new StubAiProvider();
                return CreateAnthropic(settings, spec, apiKey);
            }

            // OpenAI-compatible family: OpenAI, Azure, Ollama, LM Studio, OpenRouter, DeepSeek, Groq, xAI, custom.
            if (string.IsNullOrWhiteSpace(apiKey) && spec != null && spec.RequiresApiKey)
                return new StubAiProvider();

            return CreateOpenAiCompatible(settings, spec);
        }

        private static IAiProvider CreateAnthropic(SettingsData settings, AiProviderSpec spec, string apiKey)
        {
            return new AnthropicProvider(new AnthropicOptions
            {
                BaseUrl = ResolveBaseUrl(settings, spec),
                ApiKey = apiKey,
                Model = ResolveModel(settings, spec),
                Temperature = Math.Max(0.0, Math.Min(1.0, settings.Temperature)),
                ReasoningEffort = ReasoningEffortMap.Normalize(settings.ReasoningEffort),
                ContextWindowSize = settings.ContextWindowSize > 0 ? settings.ContextWindowSize : (spec?.ContextWindowSize ?? 409600),
                TimeoutSeconds = settings.TimeoutSeconds > 0 ? settings.TimeoutSeconds : 300,
                RetryTimeout = TimeSpan.FromMinutes(settings.RetryTimeoutMinutes > 0 ? settings.RetryTimeoutMinutes : 30),
                RetryBaseDelay = TimeSpan.FromSeconds(settings.RetryBaseDelaySeconds > 0 ? settings.RetryBaseDelaySeconds : 1),
                RetryMaxDelay = TimeSpan.FromSeconds(settings.RetryMaxDelaySeconds > 0 ? settings.RetryMaxDelaySeconds : 30),
                NoRetryOn4xx = settings.NoRetryOn4xx,
                InputPricePerMillion = settings.InputPricePerMillion >= 0 ? settings.InputPricePerMillion : 0.27,
                CacheHitPricePerMillion = settings.CacheHitPricePerMillion >= 0 ? settings.CacheHitPricePerMillion : 0.07,
                OutputPricePerMillion = settings.OutputPricePerMillion >= 0 ? settings.OutputPricePerMillion : 1.10
            });
        }

        private static IAiProvider CreateOpenAiCompatible(SettingsData settings, AiProviderSpec spec)
        {
            var toolCallingMode = string.Equals(settings?.ToolCallingMode, "Native", StringComparison.OrdinalIgnoreCase)
                ? ToolCallingMode.Native
                : ToolCallingMode.JsonChat;

            var isAzure = string.Equals(spec?.Id, AiProviderId.AzureOpenAi, StringComparison.OrdinalIgnoreCase);

            return new OpenAiCompatibleProvider(new OpenAiOptions
            {
                BaseUrl = ResolveBaseUrl(settings, spec),
                ApiKey = (settings?.ApiKey ?? "").Trim(),
                Model = ResolveModel(settings, spec),
                RulesPath = PromptPaths.ResolveRulesDirectory(),
                ToolCallingMode = toolCallingMode,
                IsAzure = isAzure,
                AzureApiVersion = ResolveAzureApiVersion(settings, spec),
                AzureDeploymentName = isAzure ? (settings?.AzureDeploymentName ?? "").Trim() : "",
                ContextWindowSize = settings.ContextWindowSize > 0 ? settings.ContextWindowSize : (spec?.ContextWindowSize ?? 409600),
                TimeoutSeconds = settings.TimeoutSeconds > 0 ? settings.TimeoutSeconds : 300,
                RetryTimeout = TimeSpan.FromMinutes(settings.RetryTimeoutMinutes > 0 ? settings.RetryTimeoutMinutes : 30),
                RetryBaseDelay = TimeSpan.FromSeconds(settings.RetryBaseDelaySeconds > 0 ? settings.RetryBaseDelaySeconds : 1),
                RetryMaxDelay = TimeSpan.FromSeconds(settings.RetryMaxDelaySeconds > 0 ? settings.RetryMaxDelaySeconds : 30),
                NoRetryOn4xx = settings.NoRetryOn4xx,
                InputPricePerMillion = settings.InputPricePerMillion >= 0 ? settings.InputPricePerMillion : 0.27,
                CacheHitPricePerMillion = settings.CacheHitPricePerMillion >= 0 ? settings.CacheHitPricePerMillion : 0.07,
                OutputPricePerMillion = settings.OutputPricePerMillion >= 0 ? settings.OutputPricePerMillion : 1.10,
                Temperature = Math.Max(0.0, Math.Min(1.0, settings.Temperature)),
                ReasoningEffort = ReasoningEffortMap.Normalize(settings.ReasoningEffort)
            });
        }

        private static string ResolveBaseUrl(SettingsData settings, AiProviderSpec spec)
        {
            if (!string.IsNullOrWhiteSpace(settings?.BaseUrl))
                return settings.BaseUrl.Trim();
            return !string.IsNullOrWhiteSpace(spec?.DefaultBaseUrl) ? spec.DefaultBaseUrl : "https://api.openai.com/v1";
        }

        private static string ResolveModel(SettingsData settings, AiProviderSpec spec)
        {
            if (!string.IsNullOrWhiteSpace(settings?.Model))
                return settings.Model.Trim();
            return !string.IsNullOrWhiteSpace(spec?.DefaultModel) ? spec.DefaultModel : "gpt-4o-mini";
        }

        private static string ResolveAzureApiVersion(SettingsData settings, AiProviderSpec spec)
        {
            if (!string.IsNullOrWhiteSpace(settings?.AzureApiVersion))
                return settings.AzureApiVersion.Trim();
            return !string.IsNullOrWhiteSpace(spec?.DefaultAzureApiVersion) ? spec.DefaultAzureApiVersion : "";
        }
    }
}

