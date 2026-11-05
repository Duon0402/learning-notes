using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Filters;

namespace AspNetCoreBasics.Filters
{
    public class LogActionArgumentsAttribute : ActionFilterAttribute
    {
        public override void OnActionExecuting(ActionExecutingContext context)
        {
            // Attribute không nhận được constructor injection → lấy logger từ DI của request
            var logger = GetLogger(context);

            // Middleware không thấy được những thứ này: action nào, tham số đã bind, kết quả validate
            logger.LogInformation("Action {Action} args {Arguments} valid={IsValid}",
                context.ActionDescriptor.DisplayName,
                JsonSerializer.Serialize(context.ActionArguments),
                context.ModelState.IsValid);
        }

        public override void OnActionExecuted(ActionExecutedContext context)
        {
            GetLogger(context).LogInformation("Action {Action} done -> {Result}",
                context.ActionDescriptor.DisplayName,
                context.Result?.GetType().Name);
        }

        private static ILogger GetLogger(FilterContext context)
        {
            return context.HttpContext.RequestServices.GetRequiredService<ILogger<LogActionArgumentsAttribute>>();
        }
    }
}
