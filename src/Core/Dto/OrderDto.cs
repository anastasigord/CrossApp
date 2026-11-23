using System;
using System.Collections.Generic;

namespace Core.Dto;

// Формат файлу / імпорту. CreatedAt додано в ЛР 10 як необов'язкове поле:
// старі JSON-файли без "createdAt" читаються без помилок.
public record OrderDto(
    string Id,
    string CustomerId,
    bool IsConfirmed,
    IReadOnlyList<OrderLineDto> Lines,
    string? Status = null,
    DateTimeOffset? CreatedAt = null);