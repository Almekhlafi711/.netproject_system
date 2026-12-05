using SmartRep.Application.Abstractions.Security;

namespace SmartRep.Inventory.Application;

public sealed record DocLine(Guid ProductId, string ProductCode, string ProductName, decimal Quantity, decimal? Received, [property: CostData] decimal UnitCost, decimal? SystemQuantity, decimal? Difference);
