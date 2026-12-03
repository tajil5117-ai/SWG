import pathlib

# 1) 接口加 RemoveAsync（"跟随上级"= 删掉这条策略）
p = pathlib.Path('src/Swg.Application/Abstractions/IProtectionPolicy.cs')
s = p.read_text(encoding='utf-8')
s = s.replace('''    Task SetAsync(ProtectionPolicyScope scope, string targetKey, bool enabled, CancellationToken ct = default);''',
'''    Task SetAsync(ProtectionPolicyScope scope, string targetKey, bool enabled, CancellationToken ct = default);

    /// <summary>删掉这条策略，恢复为"跟随上一级"（模组 → 游戏 → 默认允许）。</summary>
    Task RemoveAsync(ProtectionPolicyScope scope, string targetKey, CancellationToken ct = default);''')
p.write_text(s, encoding='utf-8', newline='\n')

# 2) 仓储实现 RemoveAsync
p = pathlib.Path('src/Swg.Infrastructure/Data/Repositories/ProtectionPolicyStore.cs')
s = p.read_text(encoding='utf-8')
s = s.replace('''    public async Task<IReadOnlyDictionary<string, bool>> ListAsync''',
'''    public Task RemoveAsync(ProtectionPolicyScope scope, string targetKey, CancellationToken ct = default)
        => database.WriteAsync<bool>(async (connection, transaction, token) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "DELETE FROM setting WHERE key = $k";
            command.Parameters.AddWithValue("$k", Prefix(scope) + targetKey);
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, ct);

    public async Task<IReadOnlyDictionary<string, bool>> ListAsync''')
p.write_text(s, encoding='utf-8', newline='\n')
print('policy ok')
