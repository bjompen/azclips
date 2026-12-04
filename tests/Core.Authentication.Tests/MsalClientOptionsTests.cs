// Copyright (c) Microsoft Corporation.
// Licensed under the MIT License.

using Core.Runtime.Persistence;
using Xunit;

namespace Core.Authentication.Tests;

public class MsalClientOptionsTests
{
    [Fact]
    public void Persistence_ShouldUseInjectedStore()
    {
        var persistence = new FilePersistenceStore();
        var options = new MsalClientOptions(persistence);

        Assert.Same(persistence, options.Persistence);
        Assert.Null(options.HttpClientFactory);
    }

    [Fact]
    public void GetCacheFileName_ShouldUseTheAzurePowerShellCasing()
    {
        // Azure PowerShell names its cache 'msal.cache' and Azure CLI 'msal_token_cache'; neither uses
        // upper case, so a user of all three sees one convention on disk and in the keyring.
        Assert.StartsWith("msal.cache.user", MsalTokenCacheFactory.GetCacheFileName(plaintextUnsafe: false), StringComparison.Ordinal);
        Assert.StartsWith("msal.cache.app", MsalTokenCacheFactory.AppCachePrefix, StringComparison.Ordinal);
    }

    [Fact]
    public void GetCacheFileName_ShouldPartitionByPrefixAndProtection()
    {
        // Credential stores key records by attributes rather than path, so the prefix has to reach those
        // too, and MSAL rejects a flat file shared between the app and user caches.
        Assert.NotEqual(
            MsalTokenCacheFactory.GetCacheFileName(plaintextUnsafe: false, MsalTokenCacheFactory.AppCachePrefix),
            MsalTokenCacheFactory.GetCacheFileName(plaintextUnsafe: false, MsalTokenCacheFactory.UserCachePrefix));

        Assert.NotEqual(
            MsalTokenCacheFactory.GetCacheFileName(plaintextUnsafe: false),
            MsalTokenCacheFactory.GetCacheFileName(plaintextUnsafe: true));
    }
}
