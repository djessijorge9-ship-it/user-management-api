using UserManagementAPI.Models;

namespace UserManagementAPI.Services;

public enum WriteStatus { Saved, Missing, DuplicateEmail }

public sealed class UserStore
{
    // One lock protects both indexes. Callers receive immutable records or a page snapshot.
    private readonly object gate = new();
    private readonly SortedDictionary<int, User> users = new();
    private readonly Dictionary<string, int> emailIndex = new(StringComparer.OrdinalIgnoreCase);
    private int lastId;

    public User? Find(int id)
    {
        lock (gate) return users.GetValueOrDefault(id);
    }

    public User[] Page(int skip, int take)
    {
        lock (gate) return users.Values.Skip(skip).Take(take).ToArray();
    }

    public User? Create(string name, string email)
    {
        lock (gate)
        {
            if (emailIndex.ContainsKey(email)) return null;
            var user = new User(checked(++lastId), name, email);
            users.Add(user.Id, user);
            emailIndex.Add(email, user.Id);
            return user;
        }
    }

    public (WriteStatus Status, User? Record) Update(int id, string name, string email)
    {
        lock (gate)
        {
            if (!users.TryGetValue(id, out var current)) return (WriteStatus.Missing, null);
            if (emailIndex.TryGetValue(email, out int owner) && owner != id)
                return (WriteStatus.DuplicateEmail, null);

            var updated = new User(id, name, email);
            emailIndex.Remove(current.Email);
            emailIndex[email] = id;
            users[id] = updated;
            return (WriteStatus.Saved, updated);
        }
    }

    public bool Delete(int id)
    {
        lock (gate)
        {
            if (!users.Remove(id, out var user)) return false;
            emailIndex.Remove(user.Email);
            return true;
        }
    }
}
