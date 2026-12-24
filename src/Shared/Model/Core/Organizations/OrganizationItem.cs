using DevInstance.WebServiceToolkit.Common.Model;
using System;
using System.ComponentModel.DataAnnotations;

namespace DevInstance.DevCoreApp.Shared.Model.Core.Organizations;

public class OrganizationItem : IModelItem
{
    public string Id { get; set; }

    [Required]
    [Display(Name = "Name")]
    public string Name { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Code")]
    public string Code { get; set; } = string.Empty;

    public string? ParentId { get; set; }

    public int Level { get; set; }

    public string Path { get; set; } = string.Empty;

    [Required]
    [Display(Name = "Type")]
    public string Type { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;

    public string? Settings { get; set; }

    public int SortOrder { get; set; }

    [Display(Name = "Location")]
    public string? Location { get; set; }

    [Display(Name = "Contact Person")]
    public string? ContactPerson { get; set; }

    [Phone]
    [Display(Name = "Contact Phone")]
    public string? ContactPhone
    {
        get => contactPhone;
        // An emptied form field arrives as "", which the validation attribute rejects.
        set => contactPhone = string.IsNullOrWhiteSpace(value) ? null : value;
    }
    private string? contactPhone;

    [EmailAddress]
    [Display(Name = "Contact Email")]
    public string? ContactEmail
    {
        get => contactEmail;
        // An emptied form field arrives as "", which the validation attribute rejects.
        set => contactEmail = string.IsNullOrWhiteSpace(value) ? null : value;
    }
    private string? contactEmail;

    public DateTime CreateDate { get; set; }

    public DateTime UpdateDate { get; set; }
}
