using DeviceTransfers.Application;
using DeviceTransfers.Persistence;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DeviceTransfers.Catalog;

// What is typed in when a product is added or edited
public sealed record ProductDetails(
    string Model, string Vendor, string CategoryName, int DepartmentId,
    string? Worker = null, bool IsWorking = true, bool IsPresent = true, bool IsNewItem = true);

public static class CreateDepartment
{
    public sealed record Command(string Name) : IRequest<DepartmentSummary>;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(Product.NameMaxLength);
    }

    public sealed class Handler(InventoryDbContext context) : IRequestHandler<Command, DepartmentSummary>
    {
        public async Task<DepartmentSummary> Handle(Command request, CancellationToken cancellationToken)
        {
            var department = new Department(request.Name);
            context.Departments.Add(department);
            await context.SaveChangesAsync(cancellationToken);
            return new DepartmentSummary(department.Id, department.Name, department.IsActive);
        }
    }
}

public static class CreateProduct
{
    public sealed record Command(int InventoryCode, ProductDetails Details) : IRequest<ProductState>, ITransactionalRequest;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator()
        {
            RuleFor(x => x.InventoryCode).GreaterThan(0);
            RuleFor(x => x.Details).SetValidator(new ProductDetailsValidator());
        }
    }

    public sealed class Handler(InventoryDbContext context, IPublisher publisher) : IRequestHandler<Command, ProductState>
    {
        public async Task<ProductState> Handle(Command request, CancellationToken cancellationToken)
        {
            var details = request.Details;
            if (await context.Products.AnyAsync(p => p.InventoryCode == request.InventoryCode, cancellationToken))
            {
                throw new ConflictException($"Product with inventory code {request.InventoryCode} already exists");
            }

            var department = await context.Departments.FirstOrDefaultAsync(d => d.Id == details.DepartmentId, cancellationToken)
                ?? throw new NotFoundException($"Department with ID {details.DepartmentId} not found");

            var product = new Product(request.InventoryCode, details, department);
            context.Products.Add(product);
            await context.SaveChangesAsync(cancellationToken);

            var state = product.ToState();
            await publisher.Publish(new ProductCreatedEvent(state), cancellationToken);
            return state;
        }
    }
}

public static class UpdateProduct
{
    public sealed record Command(int Id, ProductDetails Details) : IRequest, ITransactionalRequest;

    public sealed class Validator : AbstractValidator<Command>
    {
        public Validator() => RuleFor(x => x.Details).SetValidator(new ProductDetailsValidator());
    }

    public sealed class Handler(InventoryDbContext context, IPublisher publisher) : IRequestHandler<Command>
    {
        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            var details = request.Details;
            var product = await context.Products.Include(p => p.Department).FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException($"Product with ID {request.Id} not found");
            var department = await context.Departments.FirstOrDefaultAsync(d => d.Id == details.DepartmentId, cancellationToken)
                ?? throw new NotFoundException($"Department with ID {details.DepartmentId} not found");

            var before = product.ToState();
            var wasPresent = product.IsPresent;
            product.Update(details, department);
            var after = product.ToState();

            var changes = Changes(before, after);
            if (wasPresent != product.IsPresent)
            {
                changes.Add(product.IsPresent ? "Product is present again" : "Product is not present");
            }

            // An edit that changes nothing leaves no history entry
            if (changes.Count == 0)
            {
                return;
            }

            await context.SaveChangesAsync(cancellationToken);
            await publisher.Publish(new ProductUpdatedEvent(before, after, string.Join(", ", changes)), cancellationToken);
        }

        private static List<string> Changes(ProductState before, ProductState after)
        {
            var changes = new List<string>();
            Add("Vendor", before.Vendor, after.Vendor);
            Add("Model", before.Model, after.Model);
            Add("Category", before.CategoryName, after.CategoryName);
            Add("Department", before.DepartmentName, after.DepartmentName);
            Add("Worker", before.Worker ?? "None", after.Worker ?? "None");
            if (before.IsWorking != after.IsWorking)
            {
                changes.Add(after.IsWorking ? "Product is working now" : "Product is not working");
            }

            if (before.IsNewItem != after.IsNewItem)
            {
                changes.Add(after.IsNewItem ? "Product is new now" : "Product's status changed to old");
            }

            return changes;

            void Add(string field, string from, string to)
            {
                if (from != to)
                {
                    changes.Add($"{field}: {from} → {to}");
                }
            }
        }
    }
}

public static class DeleteProduct
{
    public sealed record Command(int Id) : IRequest, ITransactionalRequest;

    public sealed class Handler(InventoryDbContext context, IPublisher publisher, ICurrentUser currentUser) : IRequestHandler<Command>
    {
        public async Task Handle(Command request, CancellationToken cancellationToken)
        {
            var product = await context.Products.Include(p => p.Department).FirstOrDefaultAsync(p => p.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException($"Product with ID {request.Id} not found");

            var state = product.ToState();
            context.Products.Remove(product);
            await context.SaveChangesAsync(cancellationToken);

            await publisher.Publish(new ProductDeletedEvent(state, currentUser.Login ?? "Unknown"), cancellationToken);
        }
    }
}

public sealed class ProductDetailsValidator : AbstractValidator<ProductDetails>
{
    // The same sizes as the columns of the history, which copies these names
    public ProductDetailsValidator()
    {
        RuleFor(x => x.Model).NotEmpty().MaximumLength(Product.NameMaxLength);
        RuleFor(x => x.Vendor).NotEmpty().MaximumLength(Product.NameMaxLength);
        RuleFor(x => x.CategoryName).NotEmpty().MaximumLength(Product.NameMaxLength);
        RuleFor(x => x.DepartmentId).GreaterThan(0);
        RuleFor(x => x.Worker).MaximumLength(Product.NameMaxLength);
    }
}

internal static class ProductMappings
{
    public static ProductState ToState(this Product product) => new(
        product.Id, product.InventoryCode, product.Model, product.Vendor, product.CategoryName,
        product.Department.Id, product.Department.Name, product.Worker, product.IsWorking, product.IsNewItem);
}
