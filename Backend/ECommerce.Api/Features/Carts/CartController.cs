using Microsoft.AspNetCore.Mvc;

namespace ECommerce.Api.Features.Carts;

/// <summary>
/// The current visitor's cart, stored in the database. Works for guests (identified by the cart cookie) and
/// for signed-in customers (identified by their token). The controller only works out WHO is asking;
/// CartService holds every rule.
/// [ApiController] returns 400 automatically when a request body fails its validation attributes.
/// </summary>
[ApiController]
[Route("api/cart")]
public sealed class CartController(ICartService cartService, CartOwnerResolver owners) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<CartResponse>> Get() =>
        Ok(await cartService.GetAsync(owners.Resolve(HttpContext, GuestTokenMode.ReadOnly)));

    [HttpPost("items")]
    public async Task<ActionResult<CartResponse>> AddItem([FromBody] AddCartItemRequest request) =>
        Ok(await cartService.AddItemAsync(owners.Resolve(HttpContext, GuestTokenMode.Create), request.ProductId, request.Quantity));

    [HttpPut("items/{productId:int}")]
    public async Task<ActionResult<CartResponse>> UpdateItem(int productId, [FromBody] UpdateCartItemRequest request) =>
        Ok(await cartService.SetQuantityAsync(owners.Resolve(HttpContext, GuestTokenMode.RenewIfPresent), productId, request.Quantity));

    [HttpDelete("items/{productId:int}")]
    public async Task<ActionResult<CartResponse>> RemoveItem(int productId) =>
        Ok(await cartService.RemoveItemAsync(owners.Resolve(HttpContext, GuestTokenMode.RenewIfPresent), productId));

    [HttpDelete]
    public async Task<ActionResult<CartResponse>> Clear() =>
        Ok(await cartService.ClearAsync(owners.Resolve(HttpContext, GuestTokenMode.RenewIfPresent)));
}
