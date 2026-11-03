namespace CSharpBasics
{
    public class UserProfile
    {
        public string Username { get; set; } = null!; // Non-nullable
        public string? Bio { get; set; }              // Nullable

        public UserProfile(string username) => Username = username;
    }

    public static class Demo05_NullableSafety
    {
        public static void Run()
        {
            // 1. Nullable Value Type (System.Nullable<int>)
            int? nullableInt = null;
            Console.WriteLine($"HasValue: {nullableInt.HasValue}, Fallback (??): {nullableInt ?? -1}");

            // Cơ chế boxing đặc biệt của Nullable Value Type
            object? boxedNull = nullableInt;
            Console.WriteLine($"Box của int? null có bằng null thật sự không? {boxedNull is null}");

            // 2. Nullable Reference Type (Compile-time analysis)
            var user = new UserProfile("duong_dev");
            int length = user.Bio?.Length ?? 0; // An toàn với toán tử ?. và ??
            Console.WriteLine($"User: {user.Username}, Bio length: {length}");
        }
    }
}
