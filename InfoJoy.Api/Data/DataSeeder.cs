using InfoJoy.Api.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace InfoJoy.Api.Data;

public static class DataSeeder
{
    private static readonly Random _rng = new(42);

    public static async Task SeedAsync(InfoJoyContext context, UserManager<AppUser> userManager, RoleManager<IdentityRole> roleManager)
    {
        // 1. Seed roles
        string[] roles = ["SuperAdmin", "TenantRole", "SubUser"];
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
                await roleManager.CreateAsync(new IdentityRole(role));
        }

        // 2. Seed SuperAdmin user
        if (await userManager.FindByEmailAsync("admin@infojoy.com") == null)
        {
            var admin = new AppUser
            {
                UserName = "admin@infojoy.com",
                Email = "admin@infojoy.com",
                FirstName = "System",
                LastName = "Administrator",
                Title = "Platform Administrator",
                CompanyName = "InfoJoy",
                City = "San Francisco",
                State = "CA",
                Country = "United States",
                TenantId = "tenant-admin-001",
                Role = "SuperAdmin",
                IsOwner = true,
                IsActive = true,
                EmailConfirmed = true,
                CreatedOnUtc = DateTime.UtcNow
            };
            var result = await userManager.CreateAsync(admin, "Admin@1234");
            if (result.Succeeded)
                await userManager.AddToRoleAsync(admin, "SuperAdmin");
        }

        // 3. Seed demo tenant
        if (!await context.Tenants.AnyAsync(t => t.TenantId == "tenant-demo-001"))
        {
            await context.Tenants.AddAsync(new Tenant
            {
                TenantId = "tenant-demo-001",
                TenantName = "InfoJoy Demo Corp",
                OwnerId = "demo@infojoy.com",
                SubscriptionName = "Professional",
                AvailableCredit = 5000,
                UserLimit = 10,
                ValidityStartFrom = DateTime.UtcNow,
                ValidityEndOn = DateTime.UtcNow.AddYears(1),
                SubscriptionStatus = "Active",
                IsActive = true,
                CreatedOnUtc = DateTime.UtcNow
            });
            await context.SaveChangesAsync();
        }

        // 4. Seed demo user
        if (await userManager.FindByEmailAsync("demo@infojoy.com") == null)
        {
            var demo = new AppUser
            {
                UserName = "demo@infojoy.com",
                Email = "demo@infojoy.com",
                FirstName = "Demo",
                LastName = "User",
                Title = "Sales Director",
                CompanyName = "InfoJoy Demo Corp",
                City = "Austin",
                State = "TX",
                Country = "United States",
                TenantId = "tenant-demo-001",
                Role = "TenantRole",
                IsOwner = true,
                IsActive = true,
                EmailConfirmed = true,
                CreatedOnUtc = DateTime.UtcNow
            };
            var result = await userManager.CreateAsync(demo, "Demo@1234");
            if (result.Succeeded)
                await userManager.AddToRoleAsync(demo, "TenantRole");
        }

        // 5. Seed subscription plans
        if (!await context.SubscriptionPlans.AnyAsync())
            await SeedSubscriptionPlansAsync(context);

        // 6. Seed companies and contacts
        if (!await context.Companies.AnyAsync())
            await SeedCompaniesAndContactsAsync(context);

        // 7. Seed lists and downloads
        if (!await context.Downloads.AnyAsync())
            await SeedListsAndDownloadsAsync(context, "tenant-demo-001", "demo@infojoy.com");

        // 8. Seed activities and notifications for demo tenant
        if (!await context.Activities.AnyAsync())
            await SeedActivitiesAndNotificationsAsync(context, "tenant-demo-001");
    }

    private static async Task SeedSubscriptionPlansAsync(InfoJoyContext context)
    {
        var plans = new List<SubscriptionPlan>
        {
            new() {
                Id = Guid.NewGuid(),
                PlanName = "Free",
                Price = 0m,
                DownloadLimit = 100,
                ViewLimit = 500,
                UsersLimit = 1,
                IsActive = true,
                StripePriceId = "",
                FeaturesJson = """["100 contact downloads/month","500 contact views","1 user","Basic search filters","CSV export"]"""
            },
            new() {
                Id = Guid.NewGuid(),
                PlanName = "Professional",
                Price = 99m,
                DownloadLimit = 2000,
                ViewLimit = 10000,
                UsersLimit = 5,
                IsActive = true,
                StripePriceId = "price_professional",
                FeaturesJson = """["2,000 contact downloads/month","10,000 contact views","5 users","Advanced search filters","CSV export","Saved searches","Suppression lists","My Lists","Email support"]"""
            },
            new() {
                Id = Guid.NewGuid(),
                PlanName = "Enterprise",
                Price = 299m,
                DownloadLimit = -1,
                ViewLimit = -1,
                UsersLimit = 25,
                IsActive = true,
                StripePriceId = "price_enterprise",
                FeaturesJson = """["Unlimited downloads","Unlimited views","25 users","All Professional features","AI semantic search","Lookalike audiences","Buying committee","Priority support","Dedicated CSM"]"""
            }
        };
        await context.SubscriptionPlans.AddRangeAsync(plans);

        // Assign Professional plan to demo tenant
        var demoPlanId = plans[1].Id;
        var demoTenant = await context.Tenants.FirstOrDefaultAsync(t => t.TenantId == "tenant-demo-001");
        if (demoTenant != null)
        {
            demoTenant.PlanId = demoPlanId;
            demoTenant.SubscriptionName = "Professional";

            context.TenantSubscriptions.Add(new TenantSubscription
            {
                Id = Guid.NewGuid(),
                TenantId = "tenant-demo-001",
                PlanId = demoPlanId,
                Status = "Active",
                ValidFrom = DateTime.UtcNow,
                ValidTo = DateTime.UtcNow.AddYears(1)
            });
        }

        await context.SaveChangesAsync();
    }

    private static async Task SeedActivitiesAndNotificationsAsync(InfoJoyContext context, string tenantId)
    {
        var demoUser = await context.Users.FirstOrDefaultAsync(u => u.TenantId == tenantId && u.IsOwner);
        var userId = demoUser?.Id ?? "";

        var activities = new List<Activity>
        {
            new() { Description = "Contact search — 142 results", EntityType = "Search", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-2) },
            new() { Description = "Contact search — 89 results", EntityType = "Search", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-3) },
            new() { Description = "Company search — 56 results", EntityType = "Search", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-4) },
            new() { Description = "Exported 245 contacts to CSV", EntityType = "Export", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-5) },
            new() { Description = "Added 32 contacts to Q1 2026 Tech Prospects", EntityType = "List", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-6) },
            new() { Description = "Contact search — 201 results", EntityType = "Search", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-8) },
            new() { Description = "Uploaded suppression list (88 emails)", EntityType = "Suppression", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-10) },
            new() { Description = "Company search — 134 results", EntityType = "Search", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-12) },
            new() { Description = "Exported 87 companies to CSV", EntityType = "Export", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-14) },
            new() { Description = "Contact search — 318 results", EntityType = "Search", EntityId = Guid.NewGuid().ToString(), UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-16) },
        };
        await context.Activities.AddRangeAsync(activities);

        var notifications = new List<Notification>
        {
            new() { Title = "Welcome to InfoJoy!", Message = "Your account is active. Start searching for contacts and companies.", Type = "Info", IsRead = true, UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-30) },
            new() { Title = "Export Ready", Message = "Your Q1 2026 Tech Prospects export (245 contacts) is ready to download.", Type = "Success", IsRead = true, ActionUrl = "/downloads", UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-5) },
            new() { Title = "Trial Ending Soon", Message = "Your free trial ends in 7 days. Upgrade to keep full access.", Type = "Warning", IsRead = false, ActionUrl = "/settings/billing", UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-1) },
            new() { Title = "New Feature: AI Semantic Search", Message = "Find contacts using natural language queries powered by ELSER.", Type = "Info", IsRead = false, ActionUrl = "/ai/semantic/contacts", UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddHours(-2) },
        };
        await context.Notifications.AddRangeAsync(notifications);

        var savedSearches = new List<SavedSearch>
        {
            new() { Name = "Tech VPs in California", SearchType = "Contact", ParamsJson = """{"SeniorityLevel":["VP"],"State":["CA"],"IndustryType":["Information Technology"]}""", UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-20) },
            new() { Name = "Healthcare Companies NYC", SearchType = "Company", ParamsJson = """{"IndustryType":["Healthcare"],"City":["New York"]}""", UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-15) },
            new() { Name = "C-Suite FinTech Contacts", SearchType = "Contact", ParamsJson = """{"SeniorityLevel":["C-Suite"],"SubIndustry":["FinTech"]}""", UserId = userId, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-10) },
        };
        await context.SavedSearches.AddRangeAsync(savedSearches);

        await context.SaveChangesAsync();
    }

    private static async Task SeedCompaniesAndContactsAsync(InfoJoyContext context)
    {
        var companies = GetCompanies();
        await context.Companies.AddRangeAsync(companies);
        await context.SaveChangesAsync();

        var contacts = GetContacts(companies);
        await context.Contacts.AddRangeAsync(contacts);
        await context.SaveChangesAsync();
    }

    private static async Task SeedListsAndDownloadsAsync(InfoJoyContext context, string tenantId, string createdBy)
    {
        // 5 UserLists
        var lists = new List<UserList>
        {
            new() { ListName = "Q1 2026 Tech Prospects", CreatedBy = createdBy, TenantId = tenantId, IsLeadList = true, RecordCount = 245, CreatedOnUtc = DateTime.UtcNow.AddDays(-90) },
            new() { ListName = "Fortune 500 CTO Contacts", CreatedBy = createdBy, TenantId = tenantId, IsLeadList = true, RecordCount = 87, CreatedOnUtc = DateTime.UtcNow.AddDays(-60) },
            new() { ListName = "Healthcare Decision Makers", CreatedBy = createdBy, TenantId = tenantId, IsLeadList = true, RecordCount = 132, CreatedOnUtc = DateTime.UtcNow.AddDays(-45) },
            new() { ListName = "Financial Services VPs", CreatedBy = createdBy, TenantId = tenantId, IsLeadList = true, RecordCount = 198, CreatedOnUtc = DateTime.UtcNow.AddDays(-30) },
            new() { ListName = "Mid-Market Manufacturing Leads", CreatedBy = createdBy, TenantId = tenantId, IsLeadList = false, RecordCount = 310, CreatedOnUtc = DateTime.UtcNow.AddDays(-15) }
        };
        await context.UserLists.AddRangeAsync(lists);

        // 10 Downloads
        var downloads = new List<Download>
        {
            new() { DownloadName = "tech_contacts_q1_2026.csv", DownloadCount = 245, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/tech_contacts_q1_2026.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-88) },
            new() { DownloadName = "fortune500_ctos_2026.csv", DownloadCount = 87, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/fortune500_ctos_2026.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-58) },
            new() { DownloadName = "healthcare_decision_makers.csv", DownloadCount = 132, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/healthcare_decision_makers.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-43) },
            new() { DownloadName = "financial_vps_northeast.csv", DownloadCount = 198, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/financial_vps_northeast.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-28) },
            new() { DownloadName = "manufacturing_leads_midwest.csv", DownloadCount = 310, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/manufacturing_leads_midwest.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-13) },
            new() { DownloadName = "saas_companies_us_2026.csv", DownloadCount = 412, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/saas_companies_us_2026.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Company", CreatedOnUtc = DateTime.UtcNow.AddDays(-75) },
            new() { DownloadName = "cybersecurity_contacts_all.csv", DownloadCount = 156, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/cybersecurity_contacts_all.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-50) },
            new() { DownloadName = "retail_ecommerce_directors.csv", DownloadCount = 89, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/retail_ecommerce_directors.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-35) },
            new() { DownloadName = "energy_sector_managers.csv", DownloadCount = 67, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/energy_sector_managers.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-20) },
            new() { DownloadName = "all_contacts_full_export.csv", DownloadCount = 1500, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/downloads/all_contacts_full_export.csv", CreatedBy = createdBy, TenantId = tenantId, DownloadType = "Contact", CreatedOnUtc = DateTime.UtcNow.AddDays(-5) }
        };
        await context.Downloads.AddRangeAsync(downloads);

        // 5 FileUploads
        var uploads = new List<FileUpload>
        {
            new() { FileName = "prospect_list_jan2026.csv", FileSize = 245760, RecordCount = 500, ValidCount = 432, InvalidCount = 38, DuplicateCount = 30, Status = "Completed", UploadType = "Contact", CreatedBy = createdBy, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-85) },
            new() { FileName = "trade_show_leads_feb2026.csv", FileSize = 102400, RecordCount = 200, ValidCount = 185, InvalidCount = 10, DuplicateCount = 5, Status = "Completed", UploadType = "Contact", CreatedBy = createdBy, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-55) },
            new() { FileName = "crm_export_contacts.csv", FileSize = 512000, RecordCount = 1000, ValidCount = 890, InvalidCount = 75, DuplicateCount = 35, Status = "Completed", UploadType = "Contact", CreatedBy = createdBy, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-40) },
            new() { FileName = "partner_company_list.csv", FileSize = 81920, RecordCount = 150, ValidCount = 142, InvalidCount = 5, DuplicateCount = 3, Status = "Completed", UploadType = "Company", CreatedBy = createdBy, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-22) },
            new() { FileName = "inbound_leads_mar2026.csv", FileSize = 163840, RecordCount = 320, ValidCount = 0, InvalidCount = 0, DuplicateCount = 0, Status = "Processing", UploadType = "Contact", CreatedBy = createdBy, TenantId = tenantId, CreatedOnUtc = DateTime.UtcNow.AddDays(-1) }
        };
        await context.FileUploads.AddRangeAsync(uploads);

        // 3 ExchangeData records
        var exchanges = new List<ExchangeData>
        {
            new() { TenantId = tenantId, ExchangeDataName = "Tech Contacts Bundle Q4 2025", RecordCount = 750, ValidCount = 698, InvalidCount = 32, DuplicateCount = 20, CreditScore = 349.50m, IsFileGenerated = true, IsCreditGiven = true, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/exchange/tech_bundle_q4_2025.csv", UploadOnUtc = DateTime.UtcNow.AddDays(-120) },
            new() { TenantId = tenantId, ExchangeDataName = "Healthcare Professionals 2025", RecordCount = 400, ValidCount = 378, InvalidCount = 15, DuplicateCount = 7, CreditScore = 189.00m, IsFileGenerated = true, IsCreditGiven = true, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/exchange/healthcare_2025.csv", UploadOnUtc = DateTime.UtcNow.AddDays(-60) },
            new() { TenantId = tenantId, ExchangeDataName = "Finance Decision Makers Pack", RecordCount = 250, ValidCount = 231, InvalidCount = 12, DuplicateCount = 7, CreditScore = 115.50m, IsFileGenerated = true, IsCreditGiven = false, AzureStorageLink = "https://infjoystorage.blob.core.windows.net/exchange/finance_pack_2026.csv", UploadOnUtc = DateTime.UtcNow.AddDays(-10) }
        };
        await context.ExchangeData.AddRangeAsync(exchanges);

        await context.SaveChangesAsync();
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Company seed data
    // ─────────────────────────────────────────────────────────────────────────
    private static List<Company> GetCompanies()
    {
        var companies = new List<Company>();

        // ── Information Technology — 40 companies ──────────────────────────
        companies.AddRange(new[]
        {
            Make("NexGen Software Solutions", "nexgensoftware.com", "123 Innovation Dr", "San Francisco", "CA", "United States", "94105", "+1-415-555-0101", "Software", "SaaS", "1001-5000", "$100M-$500M", "React, Node.js, AWS, PostgreSQL", "Leading provider of enterprise SaaS solutions for mid-market companies.", "7372"),
            Make("CloudPeak Technologies", "cloudpeaktech.com", "456 Cloud Ave", "Seattle", "WA", "United States", "98101", "+1-206-555-0102", "Information Technology", "Cloud", "501-1000", "$50M-$100M", "AWS, Azure, Kubernetes, Terraform", "Cloud infrastructure and migration services for Fortune 1000.", "7374"),
            Make("Apex AI Labs", "apexailabs.io", "789 ML Blvd", "Palo Alto", "CA", "United States", "94301", "+1-650-555-0103", "Information Technology", "AI/ML", "201-500", "$10M-$50M", "Python, TensorFlow, PyTorch, Spark", "Cutting-edge machine learning and AI consulting firm.", "7372"),
            Make("Fortify Cybersecurity", "fortifycyber.com", "321 Shield St", "Austin", "TX", "United States", "78701", "+1-512-555-0104", "Information Technology", "Cybersecurity", "501-1000", "$50M-$100M", "SIEM, Zero Trust, Palo Alto Networks, Splunk", "Enterprise cybersecurity, threat detection, and compliance.", "7382"),
            Make("DataStream Analytics", "datastreamanalytics.com", "654 Data Lane", "New York", "NY", "United States", "10001", "+1-212-555-0105", "Information Technology", "Data Analytics", "1001-5000", "$100M-$500M", "Snowflake, Tableau, dbt, Airflow", "Business intelligence and data warehouse modernization.", "7372"),
            Make("SkyBridge SaaS", "skybridgesaas.com", "987 Platform Rd", "Chicago", "IL", "United States", "60601", "+1-312-555-0106", "Information Technology", "SaaS", "201-500", "$10M-$50M", "Salesforce, HubSpot, Stripe, React", "CRM and marketing automation platform for B2B companies.", "7372"),
            Make("Innovatech Systems", "innovatechsystems.com", "147 Enterprise Blvd", "Boston", "MA", "United States", "02101", "+1-617-555-0107", "Information Technology", "Software", "5001-10000", "$500M-$1B", "Java, Spring Boot, Oracle, SAP", "Enterprise resource planning and business process automation.", "7372"),
            Make("QuantumEdge Computing", "quantumedge.io", "258 Quantum Dr", "San Jose", "CA", "United States", "95101", "+1-408-555-0108", "Information Technology", "Cloud", "51-200", "$1M-$10M", "Quantum APIs, AWS Braket, Python", "Quantum computing research and hybrid cloud solutions.", "7374"),
            Make("CyberVault Inc", "cybervault.com", "369 Security Pkwy", "Denver", "CO", "United States", "80201", "+1-303-555-0109", "Information Technology", "Cybersecurity", "201-500", "$10M-$50M", "CrowdStrike, Okta, HashiCorp Vault", "Identity and access management, endpoint protection.", "7382"),
            Make("ProLogic Software", "prologicsoftware.com", "741 Logic Ave", "Atlanta", "GA", "United States", "30301", "+1-404-555-0110", "Information Technology", "Software", "1001-5000", "$100M-$500M", ".NET, Azure, SQL Server, Power BI", "Custom software development and Microsoft ecosystem consulting.", "7372"),
            Make("RapidScale Cloud", "rapidscalecloud.com", "852 Scale St", "Charlotte", "NC", "United States", "28201", "+1-704-555-0111", "Information Technology", "Cloud", "201-500", "$50M-$100M", "AWS, VMware, NetApp, Cisco", "Managed cloud services and data center transformation.", "7374"),
            Make("NeuralWave AI", "neuralwave.ai", "963 Neural Rd", "San Diego", "CA", "United States", "92101", "+1-619-555-0112", "Information Technology", "AI/ML", "51-200", "$10M-$50M", "PyTorch, ONNX, FastAPI, Redis", "Natural language processing and computer vision solutions.", "7372"),
            Make("SecureLayer Technologies", "securelayer.tech", "159 Perimeter Dr", "Dallas", "TX", "United States", "75201", "+1-972-555-0113", "Information Technology", "Cybersecurity", "501-1000", "$50M-$100M", "Fortinet, Check Point, Qualys", "Network security and penetration testing services.", "7382"),
            Make("DataForge Analytics", "dataforgeanalytics.com", "357 Insight Blvd", "Minneapolis", "MN", "United States", "55401", "+1-612-555-0114", "Information Technology", "Data Analytics", "201-500", "$10M-$50M", "Databricks, Looker, Kafka, Spark", "Real-time data pipelines and analytics engineering.", "7372"),
            Make("PlatformOne SaaS", "platformone.io", "486 Orbit Lane", "Miami", "FL", "United States", "33101", "+1-305-555-0115", "Information Technology", "SaaS", "51-200", "$1M-$10M", "Next.js, Supabase, Stripe, Vercel", "No-code workflow automation for operations teams.", "7372"),
            Make("InfraTech Solutions", "infratechsolutions.com", "624 Infrastructure Way", "Phoenix", "AZ", "United States", "85001", "+1-602-555-0116", "Information Technology", "Cloud", "1001-5000", "$100M-$500M", "Red Hat, Ansible, Terraform, OpenShift", "DevOps transformation and infrastructure automation.", "7374"),
            Make("Synapse AI", "synapse.ai", "753 Mind St", "Portland", "OR", "United States", "97201", "+1-503-555-0117", "Information Technology", "AI/ML", "51-200", "$10M-$50M", "OpenAI API, LangChain, Pinecone, FastAPI", "Enterprise AI assistants and LLM integration.", "7372"),
            Make("ByteGuard Security", "byteguard.com", "864 Firewall Rd", "Salt Lake City", "UT", "United States", "84101", "+1-801-555-0118", "Information Technology", "Cybersecurity", "201-500", "$10M-$50M", "Carbon Black, SentinelOne, Elastic", "SOC-as-a-service and managed detection and response.", "7382"),
            Make("Meridian Data Co", "meridiandata.com", "975 Data Hub Blvd", "Nashville", "TN", "United States", "37201", "+1-615-555-0119", "Information Technology", "Data Analytics", "501-1000", "$50M-$100M", "Azure Synapse, Power BI, Delta Lake", "Data governance and analytics for regulated industries.", "7372"),
            Make("CloudNine Software", "cloudninesoftware.com", "246 SaaS Circle", "Indianapolis", "IN", "United States", "46201", "+1-317-555-0120", "Information Technology", "SaaS", "201-500", "$10M-$50M", "Angular, Node.js, MongoDB, GCP", "Legal discovery and document review SaaS platform.", "7372"),
            Make("Pinnacle Tech Group", "pinnacletechgroup.co.uk", "10 Tech Square", "London", "England", "United Kingdom", "EC1A 1BB", "+44-20-7946-0101", "Information Technology", "Software", "1001-5000", "$100M-$500M", "Java, Spring, AWS, PostgreSQL", "Enterprise software and digital transformation for EMEA.", "7372"),
            Make("AlphaCloud UK", "alphacloud.co.uk", "25 Cloud Quarter", "Manchester", "England", "United Kingdom", "M1 1AD", "+44-161-555-0102", "Information Technology", "Cloud", "201-500", "$10M-$50M", "Azure, Terraform, Docker, Kubernetes", "Cloud-first managed services provider for UK SMEs.", "7374"),
            Make("TechNova Canada", "technovacanada.ca", "500 Innovation Pkwy", "Toronto", "Ontario", "Canada", "M5H 2N2", "+1-416-555-0103", "Information Technology", "SaaS", "501-1000", "$50M-$100M", "React, .NET Core, Azure, SQL Server", "HR and workforce management SaaS for Canadian enterprises.", "7372"),
            Make("Oztech Software", "oztechsoftware.com.au", "100 Digital Drive", "Sydney", "NSW", "Australia", "2000", "+61-2-5550-0101", "Information Technology", "Software", "201-500", "$10M-$50M", "Python, Django, AWS, PostgreSQL", "Government and public sector software solutions.", "7372"),
            Make("TechMind India", "techmind.in", "Plot 42, IT Park", "Bangalore", "Karnataka", "India", "560001", "+91-80-5550-0101", "Information Technology", "Software", "5001-10000", "$100M-$500M", "Java, Spring, React, Oracle", "Offshore software development and QA services.", "7372"),
            Make("Helios Analytics GmbH", "heliosanalytics.de", "Technikstrasse 15", "Berlin", "Berlin", "Germany", "10115", "+49-30-5550-0101", "Information Technology", "Data Analytics", "201-500", "$10M-$50M", "Python, Apache Flink, Kafka, ClickHouse", "Real-time streaming analytics for European enterprises.", "7372"),
            Make("CodeStream Labs", "codestreamlabs.com", "5050 Dev Lane", "Raleigh", "NC", "United States", "27601", "+1-919-555-0121", "Information Technology", "Software", "51-200", "$1M-$10M", "Go, gRPC, PostgreSQL, Redis", "API-first microservices development and consulting.", "7372"),
            Make("VaultSec Systems", "vaultsec.com", "333 Encrypt Ave", "Washington", "DC", "United States", "20001", "+1-202-555-0122", "Information Technology", "Cybersecurity", "501-1000", "$50M-$100M", "HSM, PKI, CyberArk, BeyondTrust", "Privileged access management and encryption services.", "7382"),
            Make("Horizon Cloud Partners", "horizoncloudpartners.com", "1200 Horizon Way", "Kansas City", "MO", "United States", "64101", "+1-816-555-0123", "Information Technology", "Cloud", "51-200", "$1M-$10M", "AWS, GCP, Multicloud, Kubernetes", "Cloud cost optimization and FinOps advisory.", "7374"),
            Make("SmartML Solutions", "smartmlsolutions.com", "700 Neural Ave", "Pittsburgh", "PA", "United States", "15201", "+1-412-555-0124", "Information Technology", "AI/ML", "51-200", "$10M-$50M", "Scikit-learn, MLflow, Kubeflow, Vertex AI", "Predictive analytics and ML Ops for manufacturing.", "7372"),
            Make("EnterpriseSoft Inc", "enterprisesoft.com", "900 Enterprise Dr", "Columbus", "OH", "United States", "43201", "+1-614-555-0125", "Information Technology", "Software", "1001-5000", "$100M-$500M", "SAP, Oracle ERP, Workday, Salesforce", "ERP implementation and integration services.", "7372"),
            Make("NetSentinel Security", "netsentinel.com", "440 Patrol Blvd", "Tampa", "FL", "United States", "33601", "+1-813-555-0126", "Information Technology", "Cybersecurity", "201-500", "$10M-$50M", "Darktrace, Vectra AI, ExtraHop", "Network detection and response, NDR solutions.", "7382"),
            Make("Prism Data Insights", "prismdatainsights.com", "550 Spectrum Way", "Sacramento", "CA", "United States", "95801", "+1-916-555-0127", "Information Technology", "Data Analytics", "201-500", "$10M-$50M", "Domo, MicroStrategy, Redshift, dbt", "Business intelligence and data visualization consulting.", "7372"),
            Make("CloudSpark Technologies", "cloudspark.tech", "680 Spark Dr", "Louisville", "KY", "United States", "40201", "+1-502-555-0128", "Information Technology", "Cloud", "51-200", "$10M-$50M", "Serverless, Lambda, API Gateway, CDK", "Serverless architecture and event-driven cloud solutions.", "7374"),
            Make("CognitionAI Corp", "cognitionai.com", "790 Cognitive Blvd", "San Antonio", "TX", "United States", "78201", "+1-210-555-0129", "Information Technology", "AI/ML", "201-500", "$10M-$50M", "BERT, GPT, Computer Vision, Edge AI", "Intelligent document processing and OCR automation.", "7372"),
            Make("Velox SaaS Platform", "veloxsaas.com", "820 Velocity Rd", "Memphis", "TN", "United States", "38101", "+1-901-555-0130", "Information Technology", "SaaS", "51-200", "$1M-$10M", "Vue.js, Laravel, MySQL, Redis", "Field service management SaaS for utilities and telecoms.", "7372"),
            Make("BrightPath Software UK", "brightpathsoftware.co.uk", "8 Digital Quarter", "Birmingham", "England", "United Kingdom", "B1 1AA", "+44-121-555-0103", "Information Technology", "Software", "201-500", "$10M-$50M", ".NET, Azure, SQL Server, Xamarin", "Mobile and cloud apps for UK retail and logistics.", "7372"),
            Make("DataNorth Canada", "datanorth.ca", "200 Analytics St", "Vancouver", "British Columbia", "Canada", "V5K 0A1", "+1-604-555-0104", "Information Technology", "Data Analytics", "51-200", "$1M-$10M", "Power BI, Azure, Python, Fabric", "Data modernization and reporting for Canadian enterprises.", "7372"),
            Make("TechStar India Pvt Ltd", "techstarindia.com", "Sector 62, IT Hub", "Noida", "Uttar Pradesh", "India", "201301", "+91-120-5550-0102", "Information Technology", "Software", "1001-5000", "$50M-$100M", "React, Node.js, AWS, MongoDB", "Product engineering and digital transformation services.", "7372"),
            Make("SwiftCloud GmbH", "swiftcloud.de", "Hauptstrasse 88", "Munich", "Bavaria", "Germany", "80331", "+49-89-5550-0102", "Information Technology", "Cloud", "201-500", "$10M-$50M", "Azure, DevOps, Terraform, .NET", "Microsoft cloud solutions for German Mittelstand.", "7374"),
        });

        // ── Financial Services — 20 companies ─────────────────────────────
        companies.AddRange(new[]
        {
            Make("Apex Capital Partners", "apexcapital.com", "200 Wall St", "New York", "NY", "United States", "10005", "+1-212-555-0201", "Financial Services", "Investment", "501-1000", "$500M-$1B", "Bloomberg Terminal, FactSet, Python, R", "Private equity and hedge fund investment management.", "6211"),
            Make("FinBridge Technologies", "finbridgetech.com", "350 Fintech Plaza", "San Francisco", "CA", "United States", "94107", "+1-415-555-0202", "Financial Services", "FinTech", "201-500", "$50M-$100M", "Plaid, Stripe, React, Node.js, AWS", "Open banking APIs and payment processing infrastructure.", "6099"),
            Make("Heritage Bank Corp", "heritagebancorp.com", "100 Heritage Ave", "Chicago", "IL", "United States", "60602", "+1-312-555-0203", "Financial Services", "Banking", "5001-10000", "$1B+", "FIS, Jack Henry, Salesforce, Oracle", "Regional commercial and retail banking with 200+ branches.", "6022"),
            Make("Meridian Insurance Group", "meridianinsurance.com", "450 Coverage Blvd", "Hartford", "CT", "United States", "06101", "+1-860-555-0204", "Financial Services", "Insurance", "1001-5000", "$500M-$1B", "Guidewire, Duck Creek, Salesforce, Tableau", "Property, casualty, and life insurance underwriting.", "6311"),
            Make("TrueWealth Advisors", "truewealthadvisors.com", "600 Wealth Way", "Boston", "MA", "United States", "02102", "+1-617-555-0205", "Financial Services", "Investment", "201-500", "$100M-$500M", "Orion, Black Diamond, Advent, Salesforce", "RIA serving high-net-worth individuals and family offices.", "6282"),
            Make("PaySwift Inc", "payswift.io", "750 Payment Dr", "Austin", "TX", "United States", "78702", "+1-512-555-0206", "Financial Services", "FinTech", "51-200", "$10M-$50M", "Stripe, ACH, ISO 20022, React, AWS", "B2B payments orchestration and embedded finance platform.", "6099"),
            Make("Cornerstone Credit Union", "cornerstonecredit.org", "900 Member Way", "Portland", "OR", "United States", "97202", "+1-503-555-0207", "Financial Services", "Banking", "201-500", "$50M-$100M", "Symitar, OnBase, Salesforce, Verafin", "Member-owned credit union with digital banking focus.", "6022"),
            Make("Global Risk Analytics", "globalriskanalytics.com", "1100 Risk Blvd", "New York", "NY", "United States", "10006", "+1-212-555-0208", "Financial Services", "FinTech", "501-1000", "$100M-$500M", "SAS, Moody's Analytics, Python, Hadoop", "Credit risk modeling and regulatory compliance analytics.", "6211"),
            Make("Sterling Wealth Management", "sterlingwealth.com", "1300 Sterling Ave", "Scottsdale", "AZ", "United States", "85251", "+1-480-555-0209", "Financial Services", "Investment", "201-500", "$100M-$500M", "Tamarac, Riskalyze, Morningstar, Salesforce", "Fee-only financial planning and investment management.", "6282"),
            Make("NeoBank Direct", "neobankdirect.com", "1500 Digital Banking Rd", "Miami", "FL", "United States", "33102", "+1-305-555-0210", "Financial Services", "Banking", "51-200", "$10M-$50M", "Mambu, Galileo, Twilio, AWS", "Digital-first challenger bank for freelancers and SMBs.", "6022"),
            Make("Barcliff Financial UK", "barclifffinancial.co.uk", "15 Finance Row", "London", "England", "United Kingdom", "EC2V 8RT", "+44-20-7946-0201", "Financial Services", "Banking", "1001-5000", "$500M-$1B", "Temenos, FIS, Bloomberg, Oracle", "UK commercial bank specializing in trade finance.", "6022"),
            Make("NorthernTrust Canada", "northerntrustca.com", "300 Bay St", "Toronto", "Ontario", "Canada", "M5H 2S4", "+1-416-555-0211", "Financial Services", "Investment", "1001-5000", "$500M-$1B", "Advent Geneva, FIS, Bloomberg, Salesforce", "Asset servicing and custody for institutional investors.", "6211"),
            Make("Pacific Insurance Group AU", "pacificinsurance.com.au", "50 Collins St", "Melbourne", "VIC", "Australia", "3000", "+61-3-5550-0201", "Financial Services", "Insurance", "501-1000", "$100M-$500M", "Guidewire, Salesforce, Tableau, AWS", "General and life insurance across Asia-Pacific.", "6311"),
            Make("FinanceFirst India", "financefirst.in", "DLF Cyber City", "Gurugram", "Haryana", "India", "122001", "+91-124-5550-0201", "Financial Services", "FinTech", "201-500", "$10M-$50M", "AWS, Python, React, PostgreSQL", "Digital lending and NBFC platform for Indian SMEs.", "6099"),
            Make("Deutsche Kapital GmbH", "deutschekapital.de", "Bockenheimer Anlage 44", "Frankfurt", "Hesse", "Germany", "60311", "+49-69-5550-0201", "Financial Services", "Investment", "201-500", "$100M-$500M", "Bloomberg, FactSet, SAP, Python", "Asset management and investment advisory for DACH region.", "6211"),
            Make("Bluestone Capital Corp", "bluestonecapital.com", "400 Capital Ave", "Charlotte", "NC", "United States", "28202", "+1-704-555-0212", "Financial Services", "Investment", "201-500", "$100M-$500M", "Yardi, SS&C, Bloomberg, Salesforce", "Real estate private equity and debt capital markets.", "6211"),
            Make("TrustShield Insurance", "trustshieldinsurance.com", "550 Shield Blvd", "Minneapolis", "MN", "United States", "55402", "+1-612-555-0213", "Financial Services", "Insurance", "1001-5000", "$500M-$1B", "Majesco, Sapiens, Salesforce, Tableau", "Specialty insurance for construction and manufacturing.", "6311"),
            Make("ClearPath Lending", "clearpathlending.com", "700 Mortgage Dr", "Phoenix", "AZ", "United States", "85002", "+1-602-555-0214", "Financial Services", "FinTech", "51-200", "$10M-$50M", "Encompass, Blend, Plaid, AWS", "Digital mortgage origination and servicing platform.", "6159"),
            Make("Quantum Traders LLC", "quantumtraders.com", "900 Market St", "New York", "NY", "United States", "10007", "+1-212-555-0215", "Financial Services", "Investment", "51-200", "$100M-$500M", "Kx Systems, MATLAB, Python, Bloomberg", "High-frequency trading and quantitative investment strategies.", "6211"),
            Make("RegTech Solutions", "regtechsolutions.com", "1050 Compliance Way", "Washington", "DC", "United States", "20002", "+1-202-555-0216", "Financial Services", "FinTech", "201-500", "$10M-$50M", "Actimize, Fenergo, AWS, Python", "AML, KYC, and regulatory reporting automation.", "6099"),
        });

        // ── Healthcare — 20 companies ──────────────────────────────────────
        companies.AddRange(new[]
        {
            Make("Ascend Health Systems", "ascendhealth.com", "100 Medical Center Dr", "Houston", "TX", "United States", "77001", "+1-713-555-0301", "Healthcare", "Hospitals", "10000+", "$1B+", "Epic, Cerner, Meditech, SAP", "Multi-state hospital network with 15,000+ beds.", "8062"),
            Make("BioNova Therapeutics", "bionovatherapeutics.com", "200 Research Park Blvd", "San Diego", "CA", "United States", "92121", "+1-858-555-0302", "Healthcare", "BioTech", "201-500", "$50M-$100M", "LIMS, LabVantage, Veeva, AWS", "Oncology drug discovery and clinical-stage biotech.", "2836"),
            Make("MedTech Innovations", "medtechinnovations.com", "300 Device Dr", "Minneapolis", "MN", "United States", "55403", "+1-612-555-0303", "Healthcare", "MedTech", "501-1000", "$100M-$500M", "Agile PLM, Windchill, SAP, Salesforce", "FDA-cleared diagnostic imaging and patient monitoring devices.", "3841"),
            Make("PharmaCore Inc", "pharmacore.com", "400 Pharma Blvd", "New Jersey City", "NJ", "United States", "07302", "+1-201-555-0304", "Healthcare", "Pharma", "5001-10000", "$1B+", "Veeva, SAP, Salesforce, LIMS", "Specialty pharmaceutical manufacturing and distribution.", "2830"),
            Make("HealthIT Connect", "healthitconnect.com", "500 Interop Way", "Chicago", "IL", "United States", "60603", "+1-312-555-0305", "Healthcare", "Health IT", "201-500", "$10M-$50M", "HL7, FHIR, Epic, AWS, React", "Health information exchange and interoperability platform.", "7372"),
            Make("Catalyst Diagnostics", "catalystdiagnostics.com", "600 Lab Circle", "Boston", "MA", "United States", "02103", "+1-617-555-0306", "Healthcare", "MedTech", "201-500", "$50M-$100M", "Sysmex, Beckman Coulter, LIMS, SAP", "In-vitro diagnostics and point-of-care testing solutions.", "3841"),
            Make("WellPath Clinical Systems", "wellpathclinical.com", "700 Wellness Ave", "Atlanta", "GA", "United States", "30302", "+1-404-555-0307", "Healthcare", "Health IT", "501-1000", "$50M-$100M", "Epic, Cerner, Salesforce Health Cloud, AWS", "Revenue cycle management and clinical documentation.", "7372"),
            Make("NovaBio Research", "novabioresearch.com", "800 Gene Dr", "Cambridge", "MA", "United States", "02139", "+1-617-555-0308", "Healthcare", "BioTech", "51-200", "$10M-$50M", "Benchling, Geneious, AWS, Python", "Genomics research and gene therapy development.", "2836"),
            Make("Precision Pharma Group", "precisionpharmagroup.com", "900 Precision Blvd", "Philadelphia", "PA", "United States", "19101", "+1-215-555-0309", "Healthcare", "Pharma", "1001-5000", "$500M-$1B", "Veeva, SAP, Trackwise, Salesforce", "Clinical trials management and pharmaceutical CDMO.", "2830"),
            Make("LifeLink Health", "lifelink.health", "1000 Patient Way", "Nashville", "TN", "United States", "37202", "+1-615-555-0310", "Healthcare", "Hospitals", "5001-10000", "$500M-$1B", "Epic, Cerner, Nuance, Tableau", "Regional healthcare network spanning 8 hospitals.", "8062"),
            Make("NovaMed UK", "novamed.co.uk", "22 Harley St", "London", "England", "United Kingdom", "W1G 9PL", "+44-20-7946-0301", "Healthcare", "Hospitals", "1001-5000", "$100M-$500M", "SystemOne, EMIS, NHS Digital, AWS", "Private hospital group and outpatient clinics across the UK.", "8062"),
            Make("PharmaTech Canada", "pharmatech.ca", "1200 Pharma Ave", "Montreal", "Quebec", "Canada", "H3A 1A1", "+1-514-555-0311", "Healthcare", "Pharma", "501-1000", "$100M-$500M", "Veeva, SAP, LIMS, Salesforce", "Specialty pharmaceuticals and biosimilar development.", "2830"),
            Make("MedScope Australia", "medscope.com.au", "200 Health Blvd", "Brisbane", "QLD", "Australia", "4000", "+61-7-5550-0301", "Healthcare", "MedTech", "201-500", "$50M-$100M", "SAP, PTC Windchill, Salesforce, AWS", "Surgical instruments and hospital equipment manufacturer.", "3841"),
            Make("HealthBridge India", "healthbridge.in", "Biopolis Complex", "Hyderabad", "Telangana", "India", "500081", "+91-40-5550-0301", "Healthcare", "Health IT", "501-1000", "$50M-$100M", "Epic, HL7, AWS, Angular", "Healthcare IT services for hospitals and clinics.", "7372"),
            Make("Pharma Solutions GmbH", "pharmasolutions.de", "Industriestrasse 22", "Hamburg", "Hamburg", "Germany", "20095", "+49-40-5550-0301", "Healthcare", "Pharma", "1001-5000", "$500M-$1B", "SAP, Veeva, LIMS, Trackwise", "Contract manufacturing and pharmaceutical packaging.", "2830"),
            Make("Summit Medical Devices", "summitmedical.com", "150 Summit Pkwy", "Salt Lake City", "UT", "United States", "84102", "+1-801-555-0312", "Healthcare", "MedTech", "201-500", "$50M-$100M", "PTC Creo, SAP, Salesforce, QMS", "Orthopedic implants and surgical tools manufacturer.", "3841"),
            Make("CarePath Solutions", "carepathsolutions.com", "250 Care Blvd", "Tampa", "FL", "United States", "33602", "+1-813-555-0313", "Healthcare", "Health IT", "201-500", "$10M-$50M", "Epic MyChart, Salesforce, AWS, Python", "Patient engagement and care coordination technology.", "7372"),
            Make("BioVenture Labs", "bioventurelabs.com", "350 Discovery Dr", "Research Triangle Park", "NC", "United States", "27709", "+1-919-555-0314", "Healthcare", "BioTech", "51-200", "$10M-$50M", "Benchling, AWS, Python, Jupyter", "Early-stage biotechnology focused on rare disease therapies.", "2836"),
            Make("Integrated Health Partners", "integratedhealthpartners.com", "450 Partners Way", "Denver", "CO", "United States", "80202", "+1-303-555-0315", "Healthcare", "Hospitals", "1001-5000", "$100M-$500M", "Epic, Workday, Tableau, Salesforce", "Accountable care organization and population health management.", "8062"),
            Make("RxLogic Technologies", "rxlogictech.com", "550 Pharmacy Dr", "Columbus", "OH", "United States", "43202", "+1-614-555-0316", "Healthcare", "Pharma", "201-500", "$10M-$50M", "Rx30, QS1, AWS, React", "Pharmacy management software and medication adherence tools.", "7372"),
        });

        // ── Manufacturing — 15 companies ───────────────────────────────────
        companies.AddRange(new[]
        {
            Make("PrecisionParts Manufacturing", "precisionparts.com", "100 Factory Rd", "Detroit", "MI", "United States", "48201", "+1-313-555-0401", "Manufacturing", "Automotive", "5001-10000", "$1B+", "SAP, Siemens PLM, AutoCAD, MATLAB", "Tier-1 auto parts supplier for OEM assembly lines.", "3714"),
            Make("AeroForge Systems", "aeroforge.com", "200 Aerospace Blvd", "Fort Worth", "TX", "United States", "76101", "+1-817-555-0402", "Manufacturing", "Aerospace", "1001-5000", "$500M-$1B", "CATIA, Dassault, SAP, MES", "Aerospace structures and precision machined components.", "3812"),
            Make("IndustrialOne Corp", "industrialone.com", "300 Industrial Way", "Cleveland", "OH", "United States", "44101", "+1-216-555-0403", "Manufacturing", "Industrial", "1001-5000", "$100M-$500M", "SAP ERP, Rockwell, AVEVA, MES", "Heavy industrial equipment and process automation.", "3559"),
            Make("MetalCraft Industries", "metalcraft.com", "400 Steel Blvd", "Pittsburgh", "PA", "United States", "15202", "+1-412-555-0404", "Manufacturing", "Industrial", "501-1000", "$50M-$100M", "SolidWorks, Epicor, MES, AutoCAD", "Custom metal fabrication and sheet metal stamping.", "3460"),
            Make("AutoTech Solutions", "autotechsolutions.com", "500 Auto Dr", "Nashville", "TN", "United States", "37203", "+1-615-555-0405", "Manufacturing", "Automotive", "1001-5000", "$100M-$500M", "Siemens NX, SAP, Teamcenter, AUTOSAR", "Electronic control modules and connected car technology.", "3714"),
            Make("SkyHigh Aerospace", "skyhighaerospace.com", "600 Flight Pkwy", "Seattle", "WA", "United States", "98102", "+1-206-555-0406", "Manufacturing", "Aerospace", "1001-5000", "$500M-$1B", "CATIA V5, ENOVIA, SAP S/4HANA", "Commercial aircraft interiors and aerostructures.", "3812"),
            Make("GlobalParts Inc", "globalpartsinc.com", "700 Supply Blvd", "Chicago", "IL", "United States", "60604", "+1-312-555-0407", "Manufacturing", "Industrial", "201-500", "$50M-$100M", "Infor, AutoCAD, MES, Epicor", "Industrial fasteners and hardware distribution.", "5085"),
            Make("PowerTrain Dynamics", "powertraindynamics.com", "800 Engine Ave", "Detroit", "MI", "United States", "48202", "+1-313-555-0408", "Manufacturing", "Automotive", "5001-10000", "$500M-$1B", "Siemens PLM, dSPACE, MATLAB, SAP", "Powertrain engineering and drivetrain systems.", "3714"),
            Make("Precision Aero Components", "precisionaero.com", "900 Runway Rd", "Wichita", "KS", "United States", "67201", "+1-316-555-0409", "Manufacturing", "Aerospace", "501-1000", "$100M-$500M", "CATIA, AS9100, SAP, MES", "FAA-certified aircraft structural components.", "3812"),
            Make("Titan Manufacturing AU", "titanmfg.com.au", "15 Industrial Estate", "Adelaide", "SA", "Australia", "5000", "+61-8-5550-0401", "Manufacturing", "Industrial", "1001-5000", "$100M-$500M", "SAP, AutoCAD, SolidWorks, MES", "Mining equipment and heavy machinery manufacturer.", "3559"),
            Make("AutoVision Canada", "autovisionca.com", "300 Assembly Rd", "Windsor", "Ontario", "Canada", "N9A 1A1", "+1-519-555-0410", "Manufacturing", "Automotive", "1001-5000", "$100M-$500M", "Siemens PLM, SAP, FANUC, MES", "Automotive vision systems and camera modules.", "3714"),
            Make("Ferrostahl GmbH", "ferrostahl.de", "Industriepark Nord 1", "Dusseldorf", "North Rhine-Westphalia", "Germany", "40210", "+49-211-5550-0401", "Manufacturing", "Industrial", "1001-5000", "$500M-$1B", "SAP, Siemens, AutoCAD, MES", "Steel processing and industrial components for European OEMs.", "3460"),
            Make("IndoParts Manufacturing", "indoparts.in", "MIDC Industrial Area", "Pune", "Maharashtra", "India", "411019", "+91-20-5550-0401", "Manufacturing", "Automotive", "5001-10000", "$100M-$500M", "SAP, SolidWorks, MES, AutoCAD", "Auto components export to Europe and North America.", "3714"),
            Make("CompositeTech Inc", "compositetech.com", "100 Carbon Fiber Dr", "Long Beach", "CA", "United States", "90801", "+1-562-555-0411", "Manufacturing", "Aerospace", "201-500", "$50M-$100M", "CATIA, Abaqus, SAP, MES", "Advanced composite structures for defense and commercial aerospace.", "3812"),
            Make("MidWest Fabricators", "midwestfab.com", "200 Fab Way", "St. Louis", "MO", "United States", "63101", "+1-314-555-0412", "Manufacturing", "Industrial", "201-500", "$10M-$50M", "SolidWorks, Epicor, AutoCAD, MES", "Custom metal fabrication, welding, and assembly services.", "3460"),
        });

        // ── Retail — 10 companies ──────────────────────────────────────────
        companies.AddRange(new[]
        {
            Make("TrendMart Retail", "trendmart.com", "100 Retail Blvd", "New York", "NY", "United States", "10002", "+1-212-555-0501", "Retail", "Brick & Mortar", "5001-10000", "$500M-$1B", "SAP Retail, Salesforce Commerce, Oracle", "Department store chain with 300+ locations nationwide.", "5311"),
            Make("ShopStream Online", "shopstream.com", "200 E-Commerce Dr", "Seattle", "WA", "United States", "98103", "+1-206-555-0502", "Retail", "E-Commerce", "501-1000", "$100M-$500M", "Shopify Plus, AWS, Algolia, Klaviyo", "Pure-play online retailer for home goods and electronics.", "5961"),
            Make("OmniRetail Partners", "omniretailpartners.com", "300 Omnichannel Way", "Chicago", "IL", "United States", "60605", "+1-312-555-0503", "Retail", "Omnichannel", "1001-5000", "$100M-$500M", "Manhattan Associates, SAP, Salesforce, Adobe", "Omnichannel retail technology and fulfillment services.", "5311"),
            Make("FashionForward Group", "fashionforward.com", "400 Fashion Ave", "Los Angeles", "CA", "United States", "90001", "+1-213-555-0504", "Retail", "Brick & Mortar", "1001-5000", "$100M-$500M", "Centric PLM, SAP, Adobe Commerce", "Fast fashion retailer with strong online and physical presence.", "5621"),
            Make("HomeBase Direct", "homebasedirect.com", "500 Home Dr", "Atlanta", "GA", "United States", "30303", "+1-404-555-0505", "Retail", "E-Commerce", "201-500", "$50M-$100M", "Magento, Salesforce, ShipBob, Google Ads", "Direct-to-consumer home furnishing and decor brand.", "5712"),
            Make("PureCart Technologies", "purecart.com", "600 Cart Blvd", "Austin", "TX", "United States", "78703", "+1-512-555-0506", "Retail", "E-Commerce", "51-200", "$10M-$50M", "Shopify, React, Node.js, Stripe", "Headless commerce platform for DTC brands.", "7372"),
            Make("RetailEdge Solutions", "retailedge.com", "700 Commerce Way", "Dallas", "TX", "United States", "75202", "+1-972-555-0507", "Retail", "Omnichannel", "201-500", "$10M-$50M", "Lightspeed, Square, Salesforce, AWS", "Retail POS and inventory management for SMB retailers.", "7372"),
            Make("BrightMart Superstore", "brightmart.com", "800 Grocery Blvd", "Phoenix", "AZ", "United States", "85003", "+1-602-555-0508", "Retail", "Brick & Mortar", "10000+", "$1B+", "JDA, SAP, Oracle Retail, Dunnhumby", "Regional grocery chain with loyalty program and private label.", "5411"),
            Make("ClickBuy Australia", "clickbuy.com.au", "75 Online Ave", "Perth", "WA", "Australia", "6000", "+61-8-5550-0501", "Retail", "E-Commerce", "201-500", "$10M-$50M", "Shopify, AWS, Klaviyo, Google Ads", "Leading Australian e-commerce marketplace.", "5961"),
            Make("NordRetail UK", "nordretail.co.uk", "12 High Street", "Edinburgh", "Scotland", "United Kingdom", "EH1 1AA", "+44-131-555-0501", "Retail", "Omnichannel", "501-1000", "$50M-$100M", "SAP, Salesforce, Adobe, RELEX", "Scottish retail chain with a growing UK online presence.", "5311"),
        });

        // ── Education — 8 companies ────────────────────────────────────────
        companies.AddRange(new[]
        {
            Make("EduTech Global", "edutechglobal.com", "100 Learning Lane", "San Francisco", "CA", "United States", "94108", "+1-415-555-0601", "Education", "EdTech", "201-500", "$10M-$50M", "React, Node.js, AWS, PostgreSQL", "K-12 adaptive learning platform used by 2M+ students.", "7372"),
            Make("Nexus University Online", "nexusuniversityonline.edu", "200 Campus Dr", "Phoenix", "AZ", "United States", "85004", "+1-602-555-0602", "Education", "Online Learning", "1001-5000", "$100M-$500M", "Canvas, Salesforce, Workday, AWS", "Accredited online university offering 150+ degree programs.", "8221"),
            Make("SkillForge Academy", "skillforge.io", "300 Skills Blvd", "Austin", "TX", "United States", "78704", "+1-512-555-0603", "Education", "EdTech", "51-200", "$1M-$10M", "Thinkific, React, Stripe, AWS", "Workforce upskilling and professional certification platform.", "7372"),
            Make("Bright Futures Institute", "brightfutures.edu", "400 Scholar Way", "Boston", "MA", "United States", "02104", "+1-617-555-0604", "Education", "Universities", "1001-5000", "$100M-$500M", "Banner, Blackboard, Salesforce, Workday", "Private liberal arts university with strong STEM programs.", "8221"),
            Make("LearnPath Technologies", "learnpath.com", "500 Path Dr", "Chicago", "IL", "United States", "60606", "+1-312-555-0605", "Education", "EdTech", "51-200", "$10M-$50M", "LMS, React, Python, AWS, Stripe", "Corporate LMS and learning content management system.", "7372"),
            Make("GlobalEdu Canada", "globaledu.ca", "100 Education Ave", "Ottawa", "Ontario", "Canada", "K1A 0A6", "+1-613-555-0606", "Education", "Online Learning", "51-200", "$1M-$10M", "Moodle, AWS, Angular, MySQL", "Bilingual online learning for Canadian educators.", "7372"),
            Make("EduSpark India", "eduspark.in", "Whitefield Tech Park", "Bangalore", "Karnataka", "India", "560066", "+91-80-5550-0601", "Education", "EdTech", "201-500", "$10M-$50M", "React, Node.js, AWS, MongoDB", "Test prep and higher education platform for Indian students.", "7372"),
            Make("Oxford Digital Learning UK", "oxforddigital.co.uk", "5 Learning Quarter", "Oxford", "England", "United Kingdom", "OX1 1AA", "+44-1865-555-0601", "Education", "Universities", "201-500", "$50M-$100M", "Canvas, Salesforce, Adobe, AWS", "Digital learning tools and research platforms for UK HE.", "8221"),
        });

        // ── Energy — 7 companies ───────────────────────────────────────────
        companies.AddRange(new[]
        {
            Make("SolarReach Energy", "solarreach.com", "100 Solar Blvd", "Phoenix", "AZ", "United States", "85005", "+1-602-555-0701", "Energy", "Renewable", "201-500", "$50M-$100M", "SCADA, SAP, Salesforce, GIS", "Utility-scale solar development and EPC contracting.", "4911"),
            Make("NorthStar Oil & Gas", "northstarog.com", "200 Petroleum Dr", "Houston", "TX", "United States", "77002", "+1-713-555-0702", "Energy", "Oil & Gas", "5001-10000", "$1B+", "SAP, OSIsoft PI, AspenTech, Spotfire", "Upstream exploration and production in Gulf of Mexico.", "1311"),
            Make("GridPower Utilities", "gridpower.com", "300 Grid Way", "Chicago", "IL", "United States", "60607", "+1-312-555-0703", "Energy", "Utilities", "5001-10000", "$1B+", "Oracle Utilities, SAP, GE Grid Solutions", "Electric and gas distribution utility serving 3M customers.", "4911"),
            Make("WindCrest Renewables", "windcrest.com", "400 Wind Farm Rd", "Amarillo", "TX", "United States", "79101", "+1-806-555-0704", "Energy", "Renewable", "201-500", "$50M-$100M", "SCADA, SAP, OSIsoft, GIS", "Onshore wind energy development and operations.", "4911"),
            Make("EnergyTech Solutions", "energytechsolutions.com", "500 Smart Grid Blvd", "Denver", "CO", "United States", "80203", "+1-303-555-0705", "Energy", "Utilities", "201-500", "$10M-$50M", "AutoGrid, Oracle Utilities, React, AWS", "Smart grid software and energy analytics platform.", "7372"),
            Make("EnergiNord GmbH", "energinord.de", "Windkraftstrasse 5", "Hamburg", "Hamburg", "Germany", "20096", "+49-40-5550-0701", "Energy", "Renewable", "201-500", "$50M-$100M", "SCADA, SAP, GIS, Python", "Offshore wind development and asset management.", "4911"),
            Make("Petro Canada Exploration", "petrocanadaexploration.ca", "500 Energy Way", "Calgary", "Alberta", "Canada", "T2P 2M5", "+1-403-555-0706", "Energy", "Oil & Gas", "1001-5000", "$500M-$1B", "AspenTech, SAP, OSIsoft PI, Spotfire", "Oil sands and conventional hydrocarbon exploration.", "1311"),
        });

        // ── Professional Services — 10 companies ───────────────────────────
        companies.AddRange(new[]
        {
            Make("Vertex Consulting Group", "vertexconsulting.com", "100 Consulting Ave", "New York", "NY", "United States", "10003", "+1-212-555-0801", "Professional Services", "Consulting", "1001-5000", "$500M-$1B", "Salesforce, SAP, Azure, Power BI", "Management consulting and digital transformation advisory.", "7389"),
            Make("LexCorps Legal Partners", "lexcorps.com", "200 Legal Blvd", "Chicago", "IL", "United States", "60608", "+1-312-555-0802", "Professional Services", "Legal", "501-1000", "$100M-$500M", "Thomson Reuters, iManage, NetSuite, Salesforce", "Full-service law firm specializing in M&A and IP law.", "8111"),
            Make("BrandPeak Marketing", "brandpeak.com", "300 Creative Way", "Los Angeles", "CA", "United States", "90002", "+1-213-555-0803", "Professional Services", "Marketing Agencies", "201-500", "$10M-$50M", "HubSpot, Salesforce, Adobe Creative, Google Ads", "Full-service B2B marketing and demand generation agency.", "7311"),
            Make("ProTax Advisors", "protaxadvisors.com", "400 Tax Blvd", "Dallas", "TX", "United States", "75203", "+1-972-555-0804", "Professional Services", "Consulting", "201-500", "$50M-$100M", "CCH Axcess, Thomson Reuters, Salesforce", "Tax consulting, international transfer pricing, and audit.", "8742"),
            Make("Synergy Management Group", "synergymanagement.com", "500 Synergy Dr", "Boston", "MA", "United States", "02105", "+1-617-555-0805", "Professional Services", "Consulting", "201-500", "$50M-$100M", "Monday.com, Salesforce, Microsoft 365, Power BI", "Operations consulting and process excellence for healthcare.", "8742"),
            Make("MarketDrive Agency", "marketdrive.com", "600 Agency Way", "Austin", "TX", "United States", "78705", "+1-512-555-0806", "Professional Services", "Marketing Agencies", "51-200", "$10M-$50M", "HubSpot, Marketo, Google Analytics, Figma", "Growth marketing and performance media for SaaS companies.", "7311"),
            Make("Alliance Law Firm UK", "alliancelaw.co.uk", "30 Fleet Street", "London", "England", "United Kingdom", "EC4A 2EJ", "+44-20-7946-0801", "Professional Services", "Legal", "501-1000", "$100M-$500M", "iManage, Aderant, Thomson Reuters, Salesforce", "Corporate law firm with practices in finance, tech, and disputes.", "8111"),
            Make("Accel Consulting Canada", "accelconsulting.ca", "400 Consulting Blvd", "Calgary", "Alberta", "Canada", "T2P 3J4", "+1-403-555-0807", "Professional Services", "Consulting", "201-500", "$10M-$50M", "SAP, Power BI, Salesforce, Azure", "Oil & gas and energy consulting for Western Canada.", "8742"),
            Make("CreativeForce Agency", "creativeforce.com.au", "20 Creative Quarter", "Melbourne", "VIC", "Australia", "3001", "+61-3-5550-0801", "Professional Services", "Marketing Agencies", "51-200", "$1M-$10M", "Adobe Creative, HubSpot, Hootsuite, Figma", "Brand strategy and digital marketing for Australian SMBs.", "7311"),
            Make("Beratung Plus GmbH", "beratungplus.de", "Konsulentstrasse 10", "Cologne", "North Rhine-Westphalia", "Germany", "50667", "+49-221-5550-0801", "Professional Services", "Consulting", "201-500", "$10M-$50M", "SAP, Power BI, Azure, Microsoft 365", "SAP consulting and business process optimization.", "8742"),
        });

        // ── Real Estate — 5 companies ──────────────────────────────────────
        companies.AddRange(new[]
        {
            Make("Cornerstone Realty Group", "cornerstonerealty.com", "100 Property Way", "New York", "NY", "United States", "10004", "+1-212-555-0901", "Real Estate", "Commercial Real Estate", "201-500", "$50M-$100M", "Yardi, MRI Software, Salesforce, CoStar", "Commercial real estate investment and property management.", "6512"),
            Make("Summit Property Partners", "summitproperty.com", "200 Summit Dr", "Los Angeles", "CA", "United States", "90003", "+1-213-555-0902", "Real Estate", "Residential Real Estate", "51-200", "$10M-$50M", "Buildium, Salesforce, DocuSign, Zillow API", "Residential real estate investment and property management.", "6512"),
            Make("Urban Develop Corp", "urbandevelop.com", "300 Urban Blvd", "Chicago", "IL", "United States", "60609", "+1-312-555-0903", "Real Estate", "Commercial Real Estate", "201-500", "$100M-$500M", "Procore, Yardi, Salesforce, AutoCAD", "Urban mixed-use real estate development and construction.", "1531"),
            Make("Horizon PropTech", "horizonproptech.com", "400 PropTech Lane", "Austin", "TX", "United States", "78706", "+1-512-555-0904", "Real Estate", "PropTech", "51-200", "$1M-$10M", "React, Node.js, AWS, Mapbox", "AI-powered commercial real estate analytics platform.", "7372"),
            Make("NationalHomes Realty", "nationalhomes.com", "500 Homes Dr", "Phoenix", "AZ", "United States", "85006", "+1-602-555-0905", "Real Estate", "Residential Real Estate", "1001-5000", "$100M-$500M", "SAP, Salesforce, DocuSign, Tableau", "National residential homebuilder and real estate developer.", "1531"),
        });

        // ── Transportation & Logistics — 5 companies ───────────────────────
        companies.AddRange(new[]
        {
            Make("SwiftLogix Inc", "swiftlogix.com", "100 Freight Blvd", "Memphis", "TN", "United States", "38102", "+1-901-555-1001", "Transportation & Logistics", "Third-Party Logistics", "1001-5000", "$100M-$500M", "SAP TM, Manhattan, Oracle TMS, Salesforce", "Third-party logistics and supply chain management.", "4731"),
            Make("FreightTrack Systems", "freighttrack.com", "200 Track Way", "Chicago", "IL", "United States", "60610", "+1-312-555-1002", "Transportation & Logistics", "Freight Technology", "201-500", "$10M-$50M", "AWS, React, Kafka, PostgreSQL", "Real-time freight visibility and carrier management platform.", "7372"),
            Make("Harbor Shipping Lines", "harborshipping.com", "300 Harbor Dr", "Los Angeles", "CA", "United States", "90004", "+1-213-555-1003", "Transportation & Logistics", "Ocean Freight", "5001-10000", "$1B+", "CargoWise, Oracle, SAP, Salesforce", "International ocean freight and customs brokerage.", "4412"),
            Make("AirCargo Express", "aircargoxp.com", "400 Air Freight Rd", "Atlanta", "GA", "United States", "30304", "+1-404-555-1004", "Transportation & Logistics", "Air Freight", "1001-5000", "$500M-$1B", "IBS Cargo, Oracle, Salesforce, AWS", "Air freight forwarding and express delivery services.", "4522"),
            Make("TransRail Canada", "transrail.ca", "600 Rail Blvd", "Toronto", "Ontario", "Canada", "M5V 3B1", "+1-416-555-1005", "Transportation & Logistics", "Rail Freight", "1001-5000", "$100M-$500M", "SAP, Oracle, Salesforce, ArcGIS", "Class I rail carrier for bulk commodities across Canada.", "4011"),
        });

        // ── Telecom — 5 companies ──────────────────────────────────────────
        companies.AddRange(new[]
        {
            Make("NextGen Telecom", "nextgentelecom.com", "100 Signal Blvd", "Atlanta", "GA", "United States", "30305", "+1-404-555-1101", "Telecom", "Wireless", "10000+", "$1B+", "Amdocs, Oracle, Ericsson, Salesforce", "National wireless carrier with 5G network infrastructure.", "4813"),
            Make("FiberLink Networks", "fiberlinknetworks.com", "200 Fiber Dr", "Dallas", "TX", "United States", "75204", "+1-972-555-1102", "Telecom", "Broadband", "1001-5000", "$100M-$500M", "Calix, Netcracker, Salesforce, AWS", "Rural and suburban fiber broadband provider.", "4813"),
            Make("TeleVoice Communications", "televoice.com", "300 Voice Way", "New York", "NY", "United States", "10005", "+1-212-555-1103", "Telecom", "Enterprise Telecom", "501-1000", "$50M-$100M", "Avaya, Cisco, AWS, Salesforce", "UCaaS and enterprise voice solutions for mid-market.", "4813"),
            Make("BandWidth Pro UK", "bandwidthpro.co.uk", "50 Telecom Square", "London", "England", "United Kingdom", "E1 6AN", "+44-20-7946-1101", "Telecom", "Enterprise Telecom", "501-1000", "$50M-$100M", "Nokia, Ericsson, Amdocs, Salesforce", "UK enterprise telecom and managed WAN services.", "4813"),
            Make("ConnectAsia India", "connectasia.in", "Andheri East Tech Park", "Mumbai", "Maharashtra", "India", "400069", "+91-22-5550-1101", "Telecom", "Wireless", "5001-10000", "$500M-$1B", "Amdocs, Ericsson, Oracle, Salesforce", "Pan-India mobile operator with enterprise services division.", "4813"),
        });

        // ── Other — 5 companies ────────────────────────────────────────────
        companies.AddRange(new[]
        {
            Make("FoodTech Solutions", "foodtechsolutions.com", "100 Culinary Dr", "San Francisco", "CA", "United States", "94109", "+1-415-555-1201", "Food & Beverage", "Food Technology", "201-500", "$50M-$100M", "SAP, Salesforce, AWS, React", "Farm-to-table supply chain tech and food safety compliance.", "5812"),
            Make("MediaStream Corp", "mediastream.com", "200 Media Blvd", "Los Angeles", "CA", "United States", "90005", "+1-213-555-1202", "Media & Entertainment", "Streaming", "1001-5000", "$100M-$500M", "AWS, CDN, React, Python", "OTT streaming platform and digital content distribution.", "7812"),
            Make("AgriTech Innovations", "agritech.com", "300 Farm Way", "Des Moines", "IA", "United States", "50301", "+1-515-555-1203", "Agriculture", "AgriTech", "51-200", "$10M-$50M", "Trimble, AWS, Python, React", "Precision agriculture software for large-scale farming operations.", "7372"),
            Make("HospitalityPro Systems", "hospitalitypro.com", "400 Hotel Dr", "Las Vegas", "NV", "United States", "89101", "+1-702-555-1204", "Hospitality", "Hotel Technology", "201-500", "$10M-$50M", "Oracle OPERA, Salesforce, AWS, React", "Property management systems and revenue management for hotels.", "7011"),
            Make("SmartCity Solutions", "smartcity.io", "500 Urban Tech Blvd", "Washington", "DC", "United States", "20003", "+1-202-555-1205", "Government & Public Sector", "Smart City", "201-500", "$10M-$50M", "AWS GovCloud, Esri GIS, React, Python", "IoT and data analytics for municipal governments.", "7372"),
        });

        return companies;
    }

    private static Company Make(string name, string url, string address, string city, string state, string country,
        string zip, string phone, string industry, string subIndustry, string empSize, string revenue,
        string technology, string about, string sic)
    {
        var domain = url.Split('.')[0].ToLower().Replace(" ", "");
        return new Company
        {
            CompanyId = Guid.NewGuid(),
            CompanyName = name,
            CompanyURL = "https://www." + url,
            Address = address,
            City = city,
            State = state,
            Country = country,
            ZipCode = zip,
            Phone = phone,
            Fax = phone.Replace("-0", "-1"),
            EmployeeSize = empSize,
            Revenue = revenue,
            IndustryType = industry,
            SubIndustry = subIndustry,
            Technology = technology,
            About = about,
            CompanyLinkedin = $"https://www.linkedin.com/company/{domain}",
            CompanyFacebook = $"https://www.facebook.com/{domain}",
            CompanyTwitter = $"https://twitter.com/{domain}",
            SIC_code = sic,
            RegionCode = GetRegionCode(country),
            IsActive = true,
            CreatedOnUtc = DateTime.UtcNow.AddDays(-_rng.Next(30, 730))
        };
    }

    private static string GetRegionCode(string country) => country switch
    {
        "United States" => "NA",
        "Canada" => "NA",
        "United Kingdom" => "EMEA",
        "Germany" => "EMEA",
        "Australia" => "APAC",
        "India" => "APAC",
        _ => "NA"
    };

    // ─────────────────────────────────────────────────────────────────────────
    // Contact seed data
    // ─────────────────────────────────────────────────────────────────────────
    private static readonly string[] FirstNames =
    [
        "James", "Mary", "John", "Patricia", "Robert", "Jennifer", "Michael", "Linda",
        "William", "Barbara", "David", "Elizabeth", "Richard", "Susan", "Joseph", "Jessica",
        "Thomas", "Sarah", "Charles", "Karen", "Christopher", "Lisa", "Daniel", "Nancy",
        "Matthew", "Betty", "Anthony", "Margaret", "Mark", "Sandra", "Donald", "Ashley",
        "Steven", "Dorothy", "Paul", "Kimberly", "Andrew", "Emily", "Joshua", "Donna",
        "Kevin", "Michelle", "Brian", "Carol", "George", "Amanda", "Timothy", "Melissa",
        "Ronald", "Deborah", "Edward", "Stephanie", "Jason", "Rebecca", "Jeffrey", "Laura",
        "Ryan", "Sharon", "Jacob", "Cynthia", "Gary", "Kathleen", "Nicholas", "Amy",
        "Eric", "Angela", "Jonathan", "Shirley", "Stephen", "Anna", "Larry", "Brenda",
        "Justin", "Pamela", "Scott", "Emma", "Brandon", "Nicole", "Frank", "Helen",
        "Raymond", "Samantha", "Gregory", "Katherine", "Samuel", "Christine", "Patrick", "Debra"
    ];

    private static readonly string[] LastNames =
    [
        "Smith", "Johnson", "Williams", "Brown", "Jones", "Garcia", "Miller", "Davis",
        "Rodriguez", "Martinez", "Hernandez", "Lopez", "Gonzalez", "Wilson", "Anderson",
        "Thomas", "Taylor", "Moore", "Jackson", "Martin", "Lee", "Perez", "Thompson",
        "White", "Harris", "Sanchez", "Clark", "Ramirez", "Lewis", "Robinson", "Walker",
        "Young", "Allen", "King", "Wright", "Scott", "Torres", "Nguyen", "Hill",
        "Flores", "Green", "Adams", "Nelson", "Baker", "Hall", "Rivera", "Campbell",
        "Mitchell", "Carter", "Roberts", "Gomez", "Phillips", "Evans", "Turner", "Diaz",
        "Parker", "Cruz", "Edwards", "Collins", "Reyes", "Stewart", "Morris", "Morales",
        "Murphy", "Cook", "Rogers", "Gutierrez", "Ortiz", "Morgan", "Cooper", "Peterson",
        "Bailey", "Reed", "Kelly", "Howard", "Ramos", "Kim", "Cox", "Ward",
        "Richardson", "Watson", "Brooks", "Chavez", "Wood", "James", "Bennett", "Gray",
        "Mendoza", "Ruiz", "Hughes", "Price", "Alvarez", "Castillo", "Sanders", "Patel"
    ];

    private static readonly string[] SeniorityLevels = ["C-Suite", "VP", "Director", "Manager", "Individual Contributor"];
    private static readonly double[] SeniorityWeights = [0.06, 0.12, 0.22, 0.30, 0.30];

    private static readonly string[] Departments =
    [
        "Engineering", "Marketing", "Sales", "Finance", "Operations",
        "HR", "Product", "Data & Analytics", "Business Development", "Customer Success"
    ];

    private static readonly string[] TimeZones =
    [
        "America/New_York", "America/Chicago", "America/Denver", "America/Los_Angeles",
        "America/Phoenix", "America/Toronto", "Europe/London", "Europe/Berlin",
        "Australia/Sydney", "Asia/Kolkata"
    ];

    private static readonly Dictionary<string, string[]> TitlesByLevelAndDept = new()
    {
        ["C-Suite:Engineering"]     = ["Chief Technology Officer", "Chief Information Officer", "Chief Digital Officer"],
        ["C-Suite:Marketing"]       = ["Chief Marketing Officer", "Chief Growth Officer", "Chief Brand Officer"],
        ["C-Suite:Sales"]           = ["Chief Revenue Officer", "Chief Sales Officer", "President of Sales"],
        ["C-Suite:Finance"]         = ["Chief Financial Officer", "Chief Accounting Officer", "Chief Investment Officer"],
        ["C-Suite:Operations"]      = ["Chief Operating Officer", "Chief of Staff", "Chief Transformation Officer"],
        ["C-Suite:HR"]              = ["Chief People Officer", "Chief Human Resources Officer", "CHRO"],
        ["C-Suite:Product"]         = ["Chief Product Officer", "Chief Innovation Officer", "VP Product & Engineering"],
        ["C-Suite:Data & Analytics"]= ["Chief Data Officer", "Chief Analytics Officer", "Chief AI Officer"],
        ["C-Suite:Business Development"] = ["Chief Business Officer", "Chief Strategy Officer", "President & CEO"],
        ["C-Suite:Customer Success"] = ["Chief Customer Officer", "Chief Experience Officer", "Chief Client Officer"],

        ["VP:Engineering"]          = ["VP of Engineering", "VP of Software Development", "VP of Technology"],
        ["VP:Marketing"]            = ["VP of Marketing", "VP of Demand Generation", "VP of Brand Marketing"],
        ["VP:Sales"]                = ["VP of Sales", "VP of Enterprise Sales", "VP of Commercial Sales"],
        ["VP:Finance"]              = ["VP of Finance", "VP of Financial Planning & Analysis", "VP of Treasury"],
        ["VP:Operations"]           = ["VP of Operations", "VP of Supply Chain", "VP of Business Operations"],
        ["VP:HR"]                   = ["VP of Human Resources", "VP of Talent Acquisition", "VP of People Operations"],
        ["VP:Product"]              = ["VP of Product Management", "VP of Product Development", "VP of Product Strategy"],
        ["VP:Data & Analytics"]     = ["VP of Data Science", "VP of Analytics", "VP of Data Engineering"],
        ["VP:Business Development"] = ["VP of Business Development", "VP of Strategic Partnerships", "VP of Corporate Development"],
        ["VP:Customer Success"]     = ["VP of Customer Success", "VP of Client Engagement", "VP of Account Management"],

        ["Director:Engineering"]    = ["Director of Engineering", "Director of Software Development", "Engineering Director"],
        ["Director:Marketing"]      = ["Director of Marketing", "Director of Demand Generation", "Director of Content Marketing"],
        ["Director:Sales"]          = ["Director of Sales", "Director of Enterprise Accounts", "Sales Director"],
        ["Director:Finance"]        = ["Director of Finance", "Director of Financial Planning", "Finance Director"],
        ["Director:Operations"]     = ["Director of Operations", "Director of Business Operations", "Operations Director"],
        ["Director:HR"]             = ["Director of Human Resources", "Director of Talent", "HR Director"],
        ["Director:Product"]        = ["Director of Product Management", "Product Director", "Director of Product Strategy"],
        ["Director:Data & Analytics"]= ["Director of Data Science", "Director of Analytics", "Director of Business Intelligence"],
        ["Director:Business Development"] = ["Director of Business Development", "Director of Partnerships", "Corporate Development Director"],
        ["Director:Customer Success"]     = ["Director of Customer Success", "Director of Client Services", "Director of Account Management"],

        ["Manager:Engineering"]     = ["Engineering Manager", "Software Development Manager", "Platform Engineering Manager"],
        ["Manager:Marketing"]       = ["Marketing Manager", "Demand Generation Manager", "Content Marketing Manager"],
        ["Manager:Sales"]           = ["Sales Manager", "Account Executive Manager", "Regional Sales Manager"],
        ["Manager:Finance"]         = ["Finance Manager", "Financial Analyst Manager", "FP&A Manager"],
        ["Manager:Operations"]      = ["Operations Manager", "Business Operations Manager", "Project Manager"],
        ["Manager:HR"]              = ["HR Manager", "Talent Acquisition Manager", "People Operations Manager"],
        ["Manager:Product"]         = ["Product Manager", "Senior Product Manager", "Product Owner"],
        ["Manager:Data & Analytics"]= ["Data Science Manager", "Analytics Manager", "BI Manager"],
        ["Manager:Business Development"] = ["Business Development Manager", "Partnerships Manager", "Strategic Alliances Manager"],
        ["Manager:Customer Success"]     = ["Customer Success Manager", "Account Manager", "Client Success Manager"],

        ["Individual Contributor:Engineering"]     = ["Senior Software Engineer", "Software Engineer", "Full Stack Developer", "DevOps Engineer", "Cloud Architect"],
        ["Individual Contributor:Marketing"]       = ["Marketing Specialist", "Content Strategist", "SEO Analyst", "Growth Marketer", "Email Marketing Specialist"],
        ["Individual Contributor:Sales"]           = ["Account Executive", "Sales Representative", "Business Development Representative", "Inside Sales Rep"],
        ["Individual Contributor:Finance"]         = ["Financial Analyst", "Senior Accountant", "Staff Accountant", "Revenue Analyst"],
        ["Individual Contributor:Operations"]      = ["Operations Analyst", "Business Analyst", "Project Coordinator", "Scrum Master"],
        ["Individual Contributor:HR"]              = ["HR Generalist", "Recruiter", "Talent Acquisition Specialist", "HR Business Partner"],
        ["Individual Contributor:Product"]         = ["Product Analyst", "Product Specialist", "UX Designer", "Product Designer"],
        ["Individual Contributor:Data & Analytics"]= ["Data Analyst", "Data Engineer", "Business Intelligence Analyst", "Data Scientist"],
        ["Individual Contributor:Business Development"] = ["Business Development Representative", "Partnerships Analyst", "Sales Development Representative"],
        ["Individual Contributor:Customer Success"]     = ["Customer Success Specialist", "Implementation Specialist", "Support Engineer", "Onboarding Specialist"],
    };

    private static readonly string[] Keywords =
    [
        "digital transformation", "cloud migration", "enterprise software", "data analytics",
        "sales leadership", "revenue growth", "go-to-market", "product strategy",
        "team management", "agile methodologies", "customer success", "B2B sales",
        "SaaS", "machine learning", "cybersecurity", "fintech", "healthtech",
        "supply chain", "automation", "AI", "business intelligence", "CRM",
        "demand generation", "pipeline management", "strategic partnerships"
    ];

    private static List<Contact> GetContacts(List<Company> companies)
    {
        var contacts = new List<Contact>();
        var usedEmails = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var company in companies)
        {
            int count = _rng.Next(5, 11); // 5-10 contacts per company
            var domain = ExtractDomain(company.CompanyURL);
            var usedDeptSeniority = new HashSet<string>();

            for (int i = 0; i < count; i++)
            {
                var firstName = FirstNames[_rng.Next(FirstNames.Length)];
                var lastName = LastNames[_rng.Next(LastNames.Length)];
                var seniority = PickSeniority();
                var dept = Departments[_rng.Next(Departments.Length)];

                // avoid duplicate C-Suite per dept
                var key = $"{seniority}:{dept}";
                if (seniority == "C-Suite" && usedDeptSeniority.Contains(key))
                    seniority = "VP";

                usedDeptSeniority.Add(key);

                var titleKey = $"{seniority}:{dept}";
                var titleOptions = TitlesByLevelAndDept.TryGetValue(titleKey, out var titles)
                    ? titles : ["Professional"];
                var title = titleOptions[_rng.Next(titleOptions.Length)];

                // Build unique email
                var baseEmail = $"{firstName.ToLower()}.{lastName.ToLower()}@{domain}";
                var email = baseEmail;
                int suffix = 1;
                while (usedEmails.Contains(email))
                    email = $"{firstName.ToLower()}.{lastName.ToLower()}{suffix++}@{domain}";
                usedEmails.Add(email);

                // 70% have direct phone
                var phone = _rng.NextDouble() < 0.70
                    ? $"+1-{_rng.Next(200, 999)}-{_rng.Next(200, 999)}-{_rng.Next(1000, 9999)}"
                    : "";

                // Adjust phone country code for non-US
                if (phone.Length > 0 && company.Country != "United States" && company.Country != "Canada")
                {
                    phone = company.Country switch
                    {
                        "United Kingdom" => $"+44-{_rng.Next(20, 99)}-{_rng.Next(1000, 9999)}-{_rng.Next(1000, 9999)}",
                        "Germany" => $"+49-{_rng.Next(30, 99)}-{_rng.Next(1000, 9999)}-{_rng.Next(100, 999)}",
                        "Australia" => $"+61-{_rng.Next(2, 9)}-{_rng.Next(5550, 9999)}-{_rng.Next(1000, 9999)}",
                        "India" => $"+91-{_rng.Next(80, 99)}-{_rng.Next(5550, 9999)}-{_rng.Next(1000, 9999)}",
                        _ => phone
                    };
                }

                // 80% have LinkedIn
                var linkedIn = _rng.NextDouble() < 0.80
                    ? $"https://www.linkedin.com/in/{firstName.ToLower()}-{lastName.ToLower()}-{_rng.Next(10000, 99999)}"
                    : "";

                var timeZone = company.Country switch
                {
                    "United Kingdom" => "Europe/London",
                    "Germany" => "Europe/Berlin",
                    "Australia" => "Australia/Sydney",
                    "India" => "Asia/Kolkata",
                    _ => TimeZones[_rng.Next(4)] // US TZs only
                };

                var kw1 = Keywords[_rng.Next(Keywords.Length)];
                var kw2 = Keywords[_rng.Next(Keywords.Length)];
                var keywords = kw1 == kw2 ? kw1 : $"{kw1}, {kw2}";

                contacts.Add(new Contact
                {
                    LeadProfileId = Guid.NewGuid(),
                    CompanyId = company.CompanyId,
                    FirstName = firstName,
                    LastName = lastName,
                    Email = email,
                    Title = title,
                    SeniorityLevel = seniority,
                    Department = dept,
                    DirectPhone = phone,
                    Extension = _rng.NextDouble() < 0.30 ? _rng.Next(100, 9999).ToString() : "",
                    EmployeeLinkedIn = linkedIn,
                    EmployeeFacebook = _rng.NextDouble() < 0.20
                        ? $"https://www.facebook.com/{firstName.ToLower()}.{lastName.ToLower()}"
                        : "",
                    EmployeeTwitter = _rng.NextDouble() < 0.25
                        ? $"https://twitter.com/{firstName.ToLower()}{lastName.ToLower()[0]}{_rng.Next(10, 99)}"
                        : "",
                    TimeZone = timeZone,
                    Keywords = keywords,
                    IsActive = _rng.NextDouble() > 0.03, // 97% active
                    CreatedOnUtc = DateTime.UtcNow.AddDays(-_rng.Next(1, 500))
                });
            }
        }

        return contacts;
    }

    private static string ExtractDomain(string url)
    {
        // "https://www.nexgensoftware.com" -> "nexgensoftware.com"
        var u = url.Replace("https://www.", "").Replace("http://www.", "").TrimEnd('/');
        return u;
    }

    private static string PickSeniority()
    {
        double r = _rng.NextDouble();
        double cumulative = 0;
        for (int i = 0; i < SeniorityLevels.Length; i++)
        {
            cumulative += SeniorityWeights[i];
            if (r <= cumulative)
                return SeniorityLevels[i];
        }
        return SeniorityLevels[^1];
    }
}
