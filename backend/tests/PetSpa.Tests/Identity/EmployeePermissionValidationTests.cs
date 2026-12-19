using System.ComponentModel.DataAnnotations;
using PetSpa.Core.DTOs.Identity;
namespace PetSpa.Tests.Identity;
public class EmployeePermissionValidationTests
{
    [Fact]
    public void PermissionCode_TrailingNewlineIsNotValidFormat()
    {
        var request=new PermissionsWriteRequest{RequestId=Guid.NewGuid(),Quyen=["CARE_UPDATE\n"],LyDo="Validate format"};
        var errors=new List<ValidationResult>();Assert.False(Validator.TryValidateObject(request,new ValidationContext(request),errors,true));Assert.Contains(errors,e=>e.MemberNames.Contains("Quyen[0]"));
    }
}
