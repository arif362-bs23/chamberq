namespace ChamberQ.Domain.Scheduling;

/// <summary>A medical specialty as patients see it: plain-language name, a category, and the problems it treats.</summary>
public sealed record Specialty(string Key, string Name, string Category, string Icon, IReadOnlyList<string> Conditions);

/// <summary>
/// The specialties ChamberQ knows, grouped the way patients think ("Women and children", not "OB/GYN"),
/// each with the everyday problems it treats so "diabetes" or "back pain" finds the right doctor.
/// </summary>
public static class SpecialtyCatalog
{
    public static IReadOnlyList<string> Categories { get; } =
    [
        "General care", "Women and children", "Heart and lungs", "Brain and mind",
        "Bones and muscles", "Skin, eyes, ear and teeth", "Stomach, kidney and hormones", "Cancer care",
    ];

    public static IReadOnlyList<Specialty> All { get; } =
    [
        new("medicine", "Medicine", "General care", "stethoscope",
            ["fever", "cold and flu", "high blood pressure", "diabetes", "weakness", "general check-up", "infection", "dengue", "typhoid"]),
        new("family", "Family medicine", "General care", "home",
            ["general check-up", "fever", "cough", "minor injuries", "vaccination", "health advice"]),
        new("paediatrics", "Paediatrics (children)", "Women and children", "baby",
            ["child fever", "child cough", "vaccination", "newborn care", "child growth", "diarrhoea in children", "child nutrition"]),
        new("gynaecology", "Gynaecology and obstetrics", "Women and children", "heart",
            ["pregnancy", "menstrual problems", "infertility", "PCOS", "menopause", "family planning", "white discharge"]),
        new("cardiology", "Cardiology (heart)", "Heart and lungs", "heart",
            ["chest pain", "heart disease", "palpitations", "high blood pressure", "shortness of breath", "heart attack follow-up"]),
        new("pulmonology", "Chest and lung", "Heart and lungs", "activity",
            ["asthma", "cough", "breathing problems", "tuberculosis", "COPD", "pneumonia"]),
        new("neurology", "Neurology (brain and nerves)", "Brain and mind", "brain",
            ["headache", "migraine", "stroke", "epilepsy", "numbness", "dizziness", "Parkinson's"]),
        new("psychiatry", "Psychiatry (mental health)", "Brain and mind", "brain",
            ["anxiety", "depression", "sleep problems", "stress", "addiction", "panic attacks"]),
        new("orthopaedics", "Orthopaedics (bones and joints)", "Bones and muscles", "bone",
            ["back pain", "joint pain", "fracture", "arthritis", "knee pain", "sports injury", "neck pain"]),
        new("physical", "Physical medicine and rehabilitation", "Bones and muscles", "activity",
            ["back pain", "paralysis", "physiotherapy", "frozen shoulder", "neck pain"]),
        new("dermatology", "Dermatology (skin)", "Skin, eyes, ear and teeth", "sparkle",
            ["skin rash", "acne", "allergy", "eczema", "hair loss", "fungal infection", "itching"]),
        new("ophthalmology", "Eye", "Skin, eyes, ear and teeth", "eye",
            ["eye pain", "blurred vision", "cataract", "glasses", "red eye", "glaucoma"]),
        new("ent", "ENT (ear, nose and throat)", "Skin, eyes, ear and teeth", "ear",
            ["ear pain", "hearing loss", "sinus", "tonsils", "sore throat", "nose bleeding"]),
        new("dentistry", "Dentistry", "Skin, eyes, ear and teeth", "tooth",
            ["toothache", "gum bleeding", "dental check-up", "root canal", "braces"]),
        new("gastroenterology", "Gastroenterology (stomach and liver)", "Stomach, kidney and hormones", "stomach",
            ["stomach pain", "gastric", "acidity", "liver disease", "jaundice", "hepatitis", "constipation", "diarrhoea"]),
        new("endocrinology", "Endocrinology (diabetes and hormones)", "Stomach, kidney and hormones", "drop",
            ["diabetes", "thyroid", "obesity", "hormone problems", "PCOS"]),
        new("nephrology", "Nephrology (kidney)", "Stomach, kidney and hormones", "drop",
            ["kidney disease", "dialysis", "swelling", "high creatinine"]),
        new("urology", "Urology", "Stomach, kidney and hormones", "drop",
            ["kidney stones", "urinary problems", "prostate", "burning urine"]),
        new("oncology", "Oncology (cancer)", "Cancer care", "shield",
            ["cancer", "tumour", "chemotherapy", "lump"]),
    ];

    private static readonly Dictionary<string, Specialty> ByKey = All.ToDictionary(s => s.Key);

    public static Specialty? Find(string? key) => key is not null && ByKey.TryGetValue(key, out var s) ? s : null;

    /// <summary>Specialties whose name, category or treated conditions mention the search text.</summary>
    public static IReadOnlyCollection<string> MatchKeys(string query)
    {
        var q = query.Trim();
        if (q.Length < 2)
        {
            return [];
        }

        return All.Where(s => s.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || s.Category.Contains(q, StringComparison.OrdinalIgnoreCase)
                || s.Conditions.Any(c => c.Contains(q, StringComparison.OrdinalIgnoreCase) || q.Contains(c, StringComparison.OrdinalIgnoreCase)))
            .Select(s => s.Key)
            .ToList();
    }

    /// <summary>Best effort for free-text specialties saved before the catalogue existed.</summary>
    public static string KeyFor(string specialtyText) =>
        All.FirstOrDefault(s => s.Name.StartsWith(specialtyText, StringComparison.OrdinalIgnoreCase)
            || specialtyText.Contains(s.Key, StringComparison.OrdinalIgnoreCase))?.Key ?? "medicine";
}
