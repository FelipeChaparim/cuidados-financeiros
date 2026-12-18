using System.ComponentModel.DataAnnotations;

namespace CuidadosFinanceiros.Domain.Finance;

public enum CardBrand
{
    [Display(Name = "Visa")] Visa = 1,
    [Display(Name = "Mastercard")] Mastercard = 2,
    [Display(Name = "Elo")] Elo = 3,
    [Display(Name = "American Express")] AmericanExpress = 4,
    [Display(Name = "Hipercard")] Hipercard = 5,
    [Display(Name = "Outra")] Other = 6
}

public sealed record CardProfile(string Name, CardBrand Brand, decimal Limit, int CloseDay, int DueDay,
    Guid? DefaultAccountId, FinanceColor Color, string? LastFour);

public sealed class CreditCard
{
    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public string Name { get; private set; } = null!;
    public string NameKey { get; private set; } = null!;
    public CardBrand Brand { get; private set; }
    public decimal Limit { get; private set; }
    public int CloseDay { get; private set; }
    public int DueDay { get; private set; }
    public Guid? DefaultAccountId { get; private set; }
    public FinanceColor Color { get; private set; }
    public string? LastFour { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private CreditCard() { }

    public static CreditCard Create(Guid spaceId, CardProfile profile, DateTimeOffset now)
    {
        var card = new CreditCard { SpaceId = spaceId, Id = Guid.NewGuid(), CreatedAt = now };
        card.Update(profile, hasPurchases: false);
        return card;
    }

    public void Update(CardProfile profile, bool hasPurchases)
    {
        var lastFour = string.IsNullOrWhiteSpace(profile.LastFour) ? null : profile.LastFour.Trim();
        if (lastFour is not null && (lastFour.Length != 4 || lastFour.Any(ch => ch is < '0' or > '9')))
            throw new CatalogRuleException("Informe somente os quatro últimos dígitos do cartão.");
        if (!Enum.IsDefined(profile.Brand) || !Enum.IsDefined(profile.Color) ||
            !FinancialAmount.IsValid(profile.Limit) || profile.Limit <= 0)
            throw new CatalogRuleException("Informe bandeira, cor e limite válidos.");
        if (profile.CloseDay is < 1 or > 31 || profile.DueDay is < 1 or > 31)
            throw new CatalogRuleException("Informe dias de fechamento e vencimento entre 1 e 31.");
        if (hasPurchases && (profile.CloseDay != CloseDay || profile.DueDay != DueDay))
            throw new CatalogRuleException("O ciclo do cartão fica fixo após a primeira compra para preservar as faturas.");

        Name = CatalogName.Display(profile.Name);
        NameKey = CatalogName.Key(profile.Name);
        Brand = profile.Brand;
        Limit = profile.Limit;
        CloseDay = profile.CloseDay;
        DueDay = profile.DueDay;
        DefaultAccountId = profile.DefaultAccountId;
        Color = profile.Color;
        LastFour = lastFour;
    }

    public CardCycle Cycle(DateOnly date) => CardCycle.For(date, CloseDay, DueDay);
}

public sealed class CardPurchase
{
    public Guid SpaceId { get; private set; }
    public Guid Id { get; private set; }
    public Guid CardId { get; private set; }
    public Guid CategoryId { get; private set; }
    public string Description { get; private set; } = null!;
    public DateOnly PurchaseDate { get; private set; }
    public decimal Total { get; private set; }
    public int InstallmentCount { get; private set; }

    private CardPurchase() { }

    public static CardPurchase Create(CreditCard card, Guid categoryId, string description, DateOnly purchaseDate,
        decimal total, int count)
    {
        description = description.Trim();
        if (description.Length is 0 or > CashOperation.MaxDescriptionLength || purchaseDate == default)
            throw new CatalogRuleException("Informe a descrição e a data original da compra.");

        return new CardPurchase
        {
            SpaceId = card.SpaceId, Id = Guid.NewGuid(), CardId = card.Id, CategoryId = categoryId,
            Description = description, PurchaseDate = purchaseDate, Total = total, InstallmentCount = count
        };
    }
}
