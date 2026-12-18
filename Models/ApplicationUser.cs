using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace FinAlys.Models
{
    public sealed class ApplicationUser : IdentityUser
    {
        public DateTime RegistrationDate { get; set; } = DateTime.UtcNow;

        [MaxLength(80)]
        public string? FirstName { get; set; }

        [MaxLength(80)]
        public string? LastName { get; set; }

        [NotMapped]
        public string FullName
        {
            get
            {
                var name = string.Join(" ", new[] { FirstName, LastName }
                    .Where(s => !string.IsNullOrWhiteSpace(s)));
                return name.Trim();
            }
        }

        public void SetFullName(string? fullName)
        {
            var (first, last) = SplitFullName(fullName);
            FirstName = first;
            LastName = last;
        }

        public static (string? FirstName, string? LastName) SplitFullName(string? fullName)
        {
            var text = (fullName ?? string.Empty).Trim();
            if (text.Length == 0)
                return (null, null);

            var space = text.IndexOf(' ');
            if (space < 0)
                return (text, null);

            var first = text[..space].Trim();
            var last = text[(space + 1)..].Trim();
            return (
                string.IsNullOrWhiteSpace(first) ? null : first,
                string.IsNullOrWhiteSpace(last) ? null : last);
        }
    }
}
