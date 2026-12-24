namespace Catalog.Domain;

public sealed class Product
{
    private Product() { } // EF Core

    public Product(string name, string? description, decimal price, bool isActive = true, Guid? id = null)
    {
        Id = id ?? Guid.NewGuid();
        Update(name, description, price, isActive);
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public decimal Price { get; private set; }
    public bool IsActive { get; private set; }

    public void Update(string name, string? description, decimal price, bool isActive)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 120)
            throw new ArgumentException("Name is required (max 120 characters).", nameof(name));
        if (description?.Trim().Length > 1000)
            throw new ArgumentException("Description must not exceed 1000 characters.", nameof(description));
        if (!IsValidPrice(price))
            throw new ArgumentOutOfRangeException(nameof(price), "Price must be a whole VND amount from 1 to 1,000,000,000.");

        Name = name.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Price = price;
        IsActive = isActive;
    }

    public static bool IsValidPrice(decimal price) =>
        price is >= 1 and <= 1_000_000_000 && decimal.Truncate(price) == price;
}
