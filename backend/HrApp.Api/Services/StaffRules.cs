using HrApp.Api.Models;
using System.Text.RegularExpressions;
using System.Globalization;
using System.Net.Mail;

namespace HrApp.Api.Services;

public static class StaffRules
{
    static bool Date(string value) => DateOnly.TryParseExact(value, "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    static bool Matches(string value, string pattern) => value == "" || Regex.IsMatch(value, "^" + pattern + @"\z");

    public static string? Check(Employee e)
    {
        if (e.Gender is not ("" or "Мужской" or "Женский")) return "Проверьте поле пола.";
        e.FullName = e.FullName.Trim();
        e.Position = e.Position.Trim();
        e.Department = e.Department.Trim();
        e.Email = e.Email.Trim().ToLowerInvariant();
        if (e.FullName.Length is < 2 or > 120 || !e.FullName.Any(char.IsLetter)) return "Проверьте ФИО.";
        if (e.Position.Length is < 1 or > 80 || e.Department.Length is < 1 or > 80)
            return "Заполните должность и отдел (до 80 символов).";
        if (e.Salary < 0 || e.Salary > 999999999 || decimal.Round(e.Salary,2) != e.Salary)
            return "Проверьте оклад. Допустимо до двух знаков после запятой.";
        if (!EmployeeNumberValidator.IsValid(e.Number) || !Matches(e.Number, "[1-9][0-9]{3,7}"))
            return "Табельный номер должен содержать 4–8 цифр и начинаться не с нуля.";
        if (e.Email != "" && (e.Email.Length > 254 || !MailAddress.TryCreate(e.Email, out var address)
            || address.Address != e.Email || !address.Host.Contains('.'))) return "Проверьте email.";
        if (!Matches(e.Phone, @"\+?[0-9]{10,15}")) return "Телефон должен содержать 10–15 цифр.";
        if (!Matches(e.Passport, "[0-9]{10}")) return "Паспорт — 4 цифры серии и 6 цифр номера.";
        if (!Matches(e.Snils, "[0-9]{11}")) return "СНИЛС — 11 цифр.";
        if (!Matches(e.Inn, "[0-9]{12}")) return "ИНН — 12 цифр.";
        if (e.Status is not ("Работает" or "Уволен")) return "Проверьте статус.";
        if (e.HireDate != "" && !Date(e.HireDate)) return "Проверьте дату приёма.";
        if (e.BirthDate != "" && (!Date(e.BirthDate) || string.CompareOrdinal(e.BirthDate,
            DateTime.UtcNow.ToString("yyyy-MM-dd")) >= 0 ||
            (e.HireDate != "" && string.CompareOrdinal(e.BirthDate,e.HireDate) >= 0)))
            return "Дата рождения должна предшествовать дате приёма и сегодняшнему дню.";
        return null;
    }

    public static string Changes(Employee a, Employee b)
    {
        var fields = new List<string>();
        if (a.JobId != b.JobId) fields.Add("Штатная позиция");
        if (a.Rate != b.Rate) fields.Add("Ставка");
        if (a.Gender != b.Gender) fields.Add("Пол");
        if (a.Reserve != b.Reserve) fields.Add("Кадровый резерв");
        if (a.FullName != b.FullName) fields.Add("ФИО");
        if (a.Number != b.Number) fields.Add("Табельный номер");
        if (a.Email != b.Email) fields.Add("Email");
        if (a.Phone != b.Phone) fields.Add("Телефон");
        if (a.BirthDate != b.BirthDate) fields.Add("Дата рождения");
        if (a.Department != b.Department) fields.Add("Отдел");
        if (a.Position != b.Position) fields.Add("Должность");
        if (a.Salary != b.Salary) fields.Add("Оклад");
        if (a.Status != b.Status) fields.Add("Статус");
        if (a.HireDate != b.HireDate) fields.Add("Дата приёма");
        if (a.Passport != b.Passport) fields.Add("Паспорт");
        if (a.Snils != b.Snils) fields.Add("СНИЛС");
        if (a.Inn != b.Inn) fields.Add("ИНН");
        return string.Join(", ", fields);
    }
}
