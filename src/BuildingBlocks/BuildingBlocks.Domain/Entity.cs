namespace BuildingBlocks.Domain;

/// <summary>
/// Base class for domain entities. An entity is defined by its identity, not by its attributes:
/// two entities are equal when they are of the same concrete type and have the same <see cref="Id"/>.
/// </summary>
/// <typeparam name="TId">The identifier type, for example <see cref="Guid"/> or a strongly typed id.</typeparam>
public abstract class Entity<TId> : IEquatable<Entity<TId>>
    where TId : notnull
{
    /// <summary>
    /// Initializes the entity with its identity. The identity cannot be the default value and cannot change afterwards.
    /// </summary>
    /// <exception cref="ArgumentException">Thrown when <paramref name="id"/> is the default value of <typeparamref name="TId"/>.</exception>
    protected Entity(TId id)
    {
        if (EqualityComparer<TId>.Default.Equals(id, default!))
        {
            throw new ArgumentException("An entity identifier cannot be the default value.", nameof(id));
        }

        Id = id;
    }

    /// <summary>The identity of the entity.</summary>
    public TId Id { get; }

    public bool Equals(Entity<TId>? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return GetType() == other.GetType() && EqualityComparer<TId>.Default.Equals(Id, other.Id);
    }

    public override bool Equals(object? obj) => obj is Entity<TId> other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(GetType(), Id);

    public static bool operator ==(Entity<TId>? left, Entity<TId>? right) =>
        left is null ? right is null : left.Equals(right);

    public static bool operator !=(Entity<TId>? left, Entity<TId>? right) => !(left == right);
}
