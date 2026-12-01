using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Core.Domain;

namespace Core.Abstractions;

// ЛР 11, додаткове завдання: повний async-контракт сховища
public interface IOrderStore
{
    Task<IReadOnlyList<Order>> ListAsync(CancellationToken ct = default);
    Task<Order?> GetByIdAsync(string id, CancellationToken ct = default);
    Task AddAsync(Order item, CancellationToken ct = default);
    Task UpdateAsync(Order item, CancellationToken ct = default);
    Task<bool> RemoveAsync(string id, CancellationToken ct = default);
}
