// <copyright file="ServerChanMaxNotificationProvider.cs" company="MaaAssistantArknights">
// Part of the MaaWpfGui project, maintained by the MaaAssistantArknights team (Maa Team)
// Copyright (C) 2021-2026 MaaAssistantArknights Contributors
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU Affero General Public License v3.0 only as published by
// the Free Software Foundation, either version 3 of the License, or
// any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY
// </copyright>

#nullable enable
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MaaWpfGui.Models.ExternalNotification;
using MaaWpfGui.Services.Web;
using Serilog;

namespace MaaWpfGui.Services.ExternalNotification;

public class ServerChanMaxNotificationProvider(IHttpService httpService, ServerChanMaxConfig config) : IExternalNotificationProvider
{
    private readonly ILogger _logger = Log.ForContext<ServerChanMaxNotificationProvider>();

    public async Task<bool> SendAsync(string title, string content)
    {
        var sendKey = config.SendKey.Trim();
        var match = Regex.Match(sendKey, @"\Ascx-([0-9]+)-[A-Za-z0-9]{24}\z");
        if (!match.Success)
        {
            _logger.Warning("Invalid ServerChan Max SendKey format");
            return false;
        }

        var expectedHost = $"{match.Groups[1].Value}.max.ft07.com";
        if (!Uri.TryCreate(config.PushUrl.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || !string.Equals(uri.Host, expectedHost, StringComparison.OrdinalIgnoreCase)
            || !uri.IsDefaultPort
            || uri.UserInfo.Length != 0
            || uri.Query.Length != 0
            || uri.Fragment.Length != 0
            || (uri.AbsolutePath != "/" && uri.AbsolutePath != "/v1/send"))
        {
            _logger.Warning("Invalid ServerChan Max push URL; use the HTTPS domain matching the key UID");
            return false;
        }

        var endpoint = new Uri($"https://{expectedHost}/v1/send");
        try
        {
            using var payload = new StringContent(JsonSerializer.Serialize(new { title, desp = content }), Encoding.UTF8, "application/json");
            using var response = await httpService.PostAsync(endpoint, payload, new Dictionary<string, string>
            {
                ["Authorization"] = $"Bearer {sendKey}",
            }, uriPartial: UriPartial.Authority).ConfigureAwait(false);

            if (response is null || response.StatusCode != HttpStatusCode.OK)
            {
                _logger.Warning("ServerChan Max push was not accepted, HTTP status: {StatusCode}", response?.StatusCode);
                return false;
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("message_id", out var id)
                && id.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(id.GetString()))
            {
                return true;
            }

            _logger.Warning("ServerChan Max response did not contain a message ID");
        }
        catch (Exception ex)
        {
            _logger.Warning("ServerChan Max push failed: {ErrorType}", ex.GetType().Name);
        }

        return false;
    }
}
