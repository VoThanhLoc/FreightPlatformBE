using BuildingBlocks.Domain;

namespace BuildingBlocks.UnitTests.Domain;

public sealed class EntityTests
{
    [Fact]
    public void Entities_of_same_type_with_same_id_are_equal()
    {
        var id = Guid.NewGuid();
        var a = new TestEntity(id);
        var b = new TestEntity(id);

        Assert.True(a.Equals(b));
        Assert.True(a.Equals((object)b));
        Assert.True(a == b);
        Assert.False(a != b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Entities_with_different_ids_are_not_equal()
    {
        var a = new TestEntity(Guid.NewGuid());
        var b = new TestEntity(Guid.NewGuid());

        Assert.False(a.Equals(b));
        Assert.False(a == b);
        Assert.True(a != b);
    }

    [Fact]
    public void Entities_of_different_types_with_same_id_are_not_equal()
    {
        var id = Guid.NewGuid();
        Entity<Guid> a = new TestEntity(id);
        Entity<Guid> b = new OtherTestEntity(id);

        Assert.False(a.Equals(b));
        Assert.False(a == b);
    }

    [Fact]
    public void Entity_is_not_equal_to_null()
    {
        var a = new TestEntity(Guid.NewGuid());
        TestEntity? nothing = null;

        Assert.False(a.Equals(nothing));
        Assert.False(a.Equals((object?)null));
        Assert.False(a == nothing);
        Assert.False(nothing == a);
        Assert.True((TestEntity?)null == nothing);
    }

    [Fact]
    public void Entity_cannot_be_created_with_default_id()
    {
        var exception = Assert.Throws<ArgumentException>(() => new TestEntity(Guid.Empty));

        Assert.Equal("id", exception.ParamName);
    }

    [Fact]
    public void Entity_exposes_the_id_it_was_created_with()
    {
        var id = Guid.NewGuid();

        Assert.Equal(id, new TestEntity(id).Id);
    }
}
