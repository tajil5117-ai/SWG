import pathlib

p = pathlib.Path('src/Swg.Application/Library/LibraryScanService.cs')
s = p.read_text(encoding='utf-8')

pairs = [
    ('''    int Protected = 0,
    int ProtectFailed = 0,
    int ProtectLimit = 0);''',
     '''    int Protected = 0,
    int ProtectFailed = 0,
    int ProtectSkippedByPolicy = 0,
    double? SecondsPerMod = null);'''),

    ('''    private readonly Protection.ProtectionService? _protection;''',
     '''    private readonly Protection.ProtectionService? _protection;
    private readonly IProtectionPolicy? _policy;
    private readonly IProtectionTimingStore? _timing;'''),

    ('''        Protection.ProtectionService? protection = null)''',
     '''        Protection.ProtectionService? protection = null,
        IProtectionPolicy? policy = null,
        IProtectionTimingStore? timing = null)'''),

    ('''        _protection = protection;
    }''',
     '''        _protection = protection;
        _policy = policy;
        _timing = timing;
    }'''),

    ('''    public async Task<LibraryScanSummary> ScanAsync(int autoProtectLimit = 0, CancellationToken cancellationToken = default)''',
     '''    public async Task<LibraryScanSummary> ScanAsync(bool autoProtect = false, CancellationToken cancellationToken = default)'''),

    ('''        var protectedCount = 0;
        var protectFailed = 0;''',
     '''        var protectedCount = 0;
        var protectFailed = 0;
        var skippedByPolicy = 0;
        var protectStartedAt = _clock.UtcNow;'''),

    ('''                if (_protection is not null
                    && autoProtectLimit > 0
                    && protectedCount < autoProtectLimit
                    && contentDirectory is not null''',
     '''                if (_protection is not null
                    && autoProtect
                    && contentDirectory is not null'''),

    ('''                    var outcome = _protection.Protect(modId, appId, item.WorkshopId, contentDirectory);''',
     '''                    var allowed = _policy is null
                        || await _policy.IsAutoProtectAllowedAsync(appId, workshopId, cancellationToken).ConfigureAwait(false);
                    if (!allowed)
                    {
                        skippedByPolicy++;
                        continue;
                    }

                    var outcome = _protection.Protect(modId, appId, item.WorkshopId, contentDirectory);'''),

    ('''            autoProtectLimit,
            _clock.UtcNow - startedAt);''',
     '''            skippedByPolicy,
            null);'''),

    ('''        _logger.Info("library.scan", "资料库扫描完成"''',
     '''        if (autoProtect && _timing is not null && protectedCount > 0)
        {
            await _timing.SaveAsync(protectedCount, _clock.UtcNow - protectStartedAt, cancellationToken).ConfigureAwait(false);
        }

        _logger.Info("library.scan", "资料库扫描完成"'''),
]

for old, new in pairs:
    if old not in s:
        print('MISS:', old.splitlines()[0][:60])
    s = s.replace(old, new, 1)

p.write_text(s, encoding='utf-8', newline='\n')
print('done')
