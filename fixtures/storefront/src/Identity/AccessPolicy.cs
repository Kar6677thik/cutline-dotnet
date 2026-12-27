namespace Identity;

public static class AccessPolicy
{
    public static bool CanBuy(string? userName) => !string.IsNullOrWhiteSpace(userName);
}
