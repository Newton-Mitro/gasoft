using Finora.Application.Companies;

namespace Finora.Application.Abstractions;

public interface ICompanyAdministrationService
{
    Task<IReadOnlyList<CompanyDto>> GetCompaniesAsync(CancellationToken cancellationToken);
    Task<CompanyDto?> GetCompanyAsync(long companyId, CancellationToken cancellationToken);
    Task<CompanyDto?> CreateCompanyAsync(CreateCompanyRequest request, CancellationToken cancellationToken);
    Task<CompanyDto?> SetCompanyLogoUrlAsync(
        long companyId,
        string logoUrl,
        CancellationToken cancellationToken);
    Task<CompanyDto?> UpdateCompanyAsync(
        long companyId,
        UpdateCompanyRequest request,
        CancellationToken cancellationToken);
    Task<CompanyDto?> DeleteCompanyAsync(long companyId, CancellationToken cancellationToken);
}
