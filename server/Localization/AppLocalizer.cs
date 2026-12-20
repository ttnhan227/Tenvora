using System.Globalization;
using System.Text.RegularExpressions;

namespace Tenvora.Api.Localization;

public class AppLocalizer : IAppLocalizer
{
    public static readonly string[] SupportedCultures = ["en", "vi", "es", "fr", "de", "pt-BR", "id"];
    public const string DefaultCulture = "en";

    private static readonly Dictionary<string, Dictionary<string, string>> Catalogs = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new(StringComparer.OrdinalIgnoreCase)
        {
            // Proposal summaries
            ["proposal.expense"] = "Record {0} for {1}?",
            ["proposal.debt_payment"] = "{0} currently owes {1}. Record a payment of {2}?",
            ["proposal.sale"] = "Record a {0} sale to {1}?",
            ["proposal.create_customer"] = "Create customer {0}?",
            ["proposal.create_customer_generic"] = "Create a customer?",
            ["proposal.create_product"] = "Create product {0}?",
            ["proposal.create_product_generic"] = "Create a product?",
            ["proposal.create_multiple_products"] = "Create {0} products ({1})?",
            ["proposal.create_supplier"] = "Create supplier {0}?",
            ["proposal.create_supplier_generic"] = "Create a supplier?",
            ["proposal.update_customer"] = "Update customer {0}?",
            ["proposal.archive_customer"] = "Archive customer {0}?",
            ["proposal.update_product"] = "Update product {0}?",
            ["proposal.archive_product"] = "Deactivate product {0}?",
            ["proposal.update_supplier"] = "Update supplier {0}?",
            ["proposal.archive_supplier"] = "Archive supplier {0}?",
            ["proposal.purchase"] = "Record a {0} purchase from {1}?",
            ["proposal.supplier_payment"] = "Record a {0} payment to {1}?",
            ["proposal.void_sale"] = "Void sale {0}?",
            ["proposal.void_purchase"] = "Void purchase {0}?",
            ["proposal.update_settings"] = "Change workspace currency to {0}?",

            // Execution messages
            ["execution.expense"] = "Expense recorded: {0} for {1}.",
            ["execution.debt_payment"] = "Payment recorded. {0} now owes {1}.",
            ["execution.sale"] = "Sale recorded. Total: {0}; remaining: {1}.",
            ["execution.create_customer"] = "Customer created: {0}.",
            ["execution.create_product"] = "Product created: {0}.",
            ["execution.create_multiple_products"] = "Created {0} products: {1}.",
            ["execution.create_supplier"] = "Supplier created: {0}.",
            ["execution.update_customer"] = "Customer updated: {0}.",
            ["execution.archive_customer"] = "Customer archived: {0}.",
            ["execution.update_product"] = "Product updated: {0}.",
            ["execution.archive_product"] = "Product deactivated: {0}.",
            ["execution.update_supplier"] = "Supplier updated: {0}.",
            ["execution.archive_supplier"] = "Supplier archived: {0}.",
            ["execution.purchase"] = "Purchase recorded. Total: {0}; remaining: {1}.",
            ["execution.supplier_payment"] = "Supplier payment recorded. Remaining balance: {0}.",
            ["execution.void_sale"] = "Sale {0} was voided.",
            ["execution.void_purchase"] = "Purchase {0} was voided.",
            ["execution.update_settings"] = "Workspace currency changed to {0}.",

            // Clarifications
            ["clarification.duplicate_candidate"] = "Candidate products contain duplicate name: {0}.",
            ["clarification.unknown"] = "I couldn't identify a supported business action. Try a sale, expense, or customer payment.",
            ["clarification.expense_amount"] = "What amount should I record?",
            ["clarification.payment_sale_no_balance"] = "This sale has no outstanding balance.",
            ["clarification.payment_amount"] = "What amount did the customer pay?",
            ["clarification.payment_customer_not_found"] = "I couldn't find that customer in this workspace. Create or select the customer first.",
            ["clarification.payment_multiple_customers"] = "I found more than one possible customer. Which one did you mean?",
            ["clarification.payment_no_balance"] = "{0} has no outstanding balance.",
            ["clarification.payment_amount_exceeds_balance"] = "{0} owes {1}, which is less than the proposed payment of {2}.",
            ["clarification.payment_spans_multiple_sales"] = "This payment spans multiple sales. Open the customer history and choose the invoices to pay.",
            ["clarification.customer_already_exists"] = "A customer named {0} already exists.",
            ["clarification.product_already_exists"] = "An active product named {0} already exists.",
            ["clarification.supplier_already_exists"] = "A supplier named {0} already exists.",
            ["clarification.supplier_payment_amount"] = "What amount did you pay the supplier?",
            ["clarification.supplier_not_found"] = "I couldn't find that supplier. Create or select the supplier first.",
            ["clarification.supplier_multiple"] = "I found more than one possible supplier. Which one did you mean?",
            ["clarification.supplier_no_balance"] = "{0} has no outstanding balance.",
            ["clarification.supplier_amount_exceeds_balance"] = "{0} is owed {1}, which is less than the proposed payment of {2}.",
            ["clarification.purchase_no_supplier"] = "Which supplier is this purchase from?",
            ["clarification.purchase_no_items"] = "Which products did you purchase?",
            ["clarification.sale_no_customer"] = "Which customer is this sale for?",
            ["clarification.sale_no_items"] = "Which products were sold?",
            ["clarification.void_sale_not_found"] = "Could not find the sale to void.",
            ["clarification.void_purchase_not_found"] = "Could not find the purchase to void.",

            // Errors & System Messages
            ["error.tell_tenvora"] = "Tell Tenvora what you want to record.",
            ["error.workspace_not_found"] = "Workspace not found.",
            ["error.action_not_found"] = "AI action not found.",
            ["error.action_already_executed"] = "This action has already been executed.",
            ["error.action_expired"] = "This action has expired. Please propose it again.",
            ["error.unauthorized_action"] = "Only workspace administrators and operations managers can propose business actions.",
            ["error.admin_only_action"] = "Only a workspace administrator can perform this action.",
            ["error.saved_result_unavailable"] = "The saved action result is unavailable.",
            ["error.account_inactive"] = "Your account is inactive. Contact your organization administrator.",
            ["error.database_readiness_failed"] = "Database readiness check failed.",
            ["error.concurrency_conflict"] = "This record was updated by another session. Refresh and try again.",
            ["error.duplicate_record"] = "A record with the same unique details already exists.",
            ["error.linked_record"] = "This record is linked to other business history and cannot be changed that way.",
            ["error.value_too_long"] = "One of the supplied values is too long. Shorten it and try again.",
            ["error.constraint_failed"] = "The supplied values violate a business rule. Review them and try again.",
            ["error.data_conflict"] = "The database could not save this change because it conflicts with existing data.",
            ["error.unexpected"] = "We couldn't complete this request. Please try again.",
            ["error.missing_product_name"] = "Product name is missing.",
            ["error.price_negative"] = "Product price cannot be negative.",
            ["error.stock_negative"] = "Stock quantity cannot drop below zero. Please verify your inventory count.",
            ["error.total_positive"] = "Transaction total amount must be greater than zero.",
            ["error.quantity_positive"] = "Item quantity must be greater than zero.",
            ["error.payment_positive"] = "Payment amount must be greater than zero.",
            ["error.expense_positive"] = "Expense amount must be greater than zero.",
            ["error.duplicate_sku"] = "A product with this SKU already exists. Please choose a different code.",
            ["error.duplicate_sale_number"] = "An invoice with this receipt number already exists.",
            ["error.duplicate_purchase_number"] = "A purchase order with this number already exists.",
            ["error.duplicate_email"] = "Email already registered.",
            ["error.duplicate_transaction"] = "This transaction has already been submitted. Please refresh to view the updated record.",
            ["error.idempotency_key_invalid"] = "Provide an Idempotency-Key header up to 80 characters.",
            ["error.idempotency_conflict_sale"] = "This idempotency key was already used for a different sale.",
            ["error.idempotency_conflict_payment"] = "This idempotency key was already used for a different payment.",
            ["error.idempotency_conflict_purchase"] = "This idempotency key was already used for a different purchase.",
            ["error.idempotency_conflict_supplier_payment"] = "This idempotency key was already used for a different supplier payment.",
            ["error.idempotency_conflict_expense"] = "This idempotency key was already used for a different expense.",
            ["error.idempotency_conflict_stock_adjustment"] = "This idempotency key was already used for a different stock adjustment.",
            ["error.status_invalid"] = "Choose Active or Archived.",
            ["error.customer_not_found"] = "Customer not found.",
            ["error.product_not_found"] = "Product not found.",
            ["error.sale_not_found"] = "Sale not found.",
            ["error.payment_not_found_on_sale"] = "Payment not found on this sale.",
            ["error.supplier_not_found"] = "Supplier not found.",
            ["error.purchase_not_found"] = "Purchase not found.",
            ["error.supplier_payment_not_found"] = "Supplier payment not found on this purchase.",
            ["error.expense_not_found"] = "Expense not found.",
            ["error.recurring_expense_not_found"] = "Recurring expense template not found.",
            ["error.payment_batch_not_found"] = "Payment batch not found.",
            ["error.user_not_found"] = "User not found.",
            ["error.tenant_not_found"] = "Tenant not found.",
            ["error.customer_name_required"] = "Customer name is required.",
            ["error.supplier_name_required"] = "Supplier name is required.",
            ["error.product_name_required"] = "Product name is required.",
            ["error.product_unit_required"] = "Product unit is required.",
            ["error.product_price_vnd_invalid"] = "Product price cannot be negative and must be a whole VND amount.",
            ["error.product_price_invalid"] = "Product price cannot be negative and may have at most four decimal places.",
            ["error.product_cost_vnd_invalid"] = "Cost price cannot be negative and must be a whole VND amount.",
            ["error.product_cost_invalid"] = "Cost price cannot be negative and may have at most four decimal places.",
            ["error.product_stock_negative"] = "Stock quantity cannot be negative.",
            ["error.product_min_stock_negative"] = "Minimum stock level cannot be negative.",
            ["error.sale_items_required"] = "Add at least one sale item.",
            ["error.sale_duplicate_product"] = "Add each product only once per sale.",
            ["error.sale_customer_required"] = "Choose an active customer in this business.",
            ["error.sale_products_unavailable"] = "One or more products are unavailable in this business.",
            ["error.sale_currency_mismatch"] = "All products must use the business currency.",
            ["error.quantity_scale_invalid"] = "Quantity must be positive and may have at most four decimal places.",
            ["error.insufficient_stock"] = "Insufficient stock for '{0}'. Available: {1}, Requested: {2}.",
            ["error.unit_price_vnd_invalid"] = "Unit price cannot be negative and must be a whole VND amount.",
            ["error.unit_price_invalid"] = "Unit price cannot be negative and may have at most four decimal places.",
            ["error.sale_total_positive"] = "Sale total must be greater than zero.",
            ["error.sale_discount_vnd_invalid"] = "Discount cannot be negative, must be a whole VND amount, and must be less than the order subtotal.",
            ["error.sale_discount_invalid"] = "Discount cannot be negative and must be less than the order subtotal.",
            ["error.sale_return_items_required"] = "Select at least one item to return.",
            ["error.sale_return_duplicate_item"] = "Each sale line can only appear once per return.",
            ["error.sale_return_not_posted"] = "Returns can only be recorded for active posted sales.",
            ["error.sale_return_item_not_found"] = "One or more selected items do not belong to this sale.",
            ["error.sale_return_qty_exceeds_returnable"] = "Return quantity for '{0}' exceeds remaining returnable quantity ({1} remaining).",
            ["error.sale_return_total_exceeds_balance"] = "Return amount cannot exceed the remaining returnable sale total of {0}.",
            ["error.sale_return_total_positive"] = "Return amount must be greater than zero.",
            ["error.idempotency_conflict_sale_return"] = "This return request conflicts with an earlier return using the same request ID.",
            ["error.sale_initial_payment_vnd_invalid"] = "Initial payment cannot be negative, must be a whole VND amount, and cannot exceed the sale total.",
            ["error.sale_initial_payment_invalid"] = "Initial payment cannot be negative or exceed the sale total.",
            ["error.walkin_paid_in_full"] = "Walk-in sales must be paid in full. Choose a named customer to record credit or partial payment.",
            ["error.sale_cannot_receive_payments"] = "This sale cannot receive payments.",
            ["error.payment_amount_vnd_invalid"] = "Payment amount must be a positive whole VND amount.",
            ["error.payment_amount_invalid"] = "Payment amount must be positive with at most four decimal places.",
            ["error.payment_exceeds_sale_balance"] = "Payment amount cannot exceed the outstanding balance of {0}.",
            ["error.payment_exceeds_total_balance"] = "Payment amount cannot exceed the total outstanding balance of {0}.",
            ["error.customer_no_outstanding_balance"] = "Customer does not have any outstanding balance.",
            ["error.supplier_no_outstanding_balance"] = "Supplier does not have any outstanding balance.",
            ["error.payment_already_reversed"] = "This payment has already been reversed.",
            ["error.payment_batch_already_reversed"] = "All payments in this batch have already been reversed.",
            ["error.sale_void_active_payments"] = "A sale with active payments cannot be voided. Reverse the payments first, or confirm void with payment reversal.",
            ["error.sale_has_returns"] = "This sale already has recorded returns and cannot be voided or edited.",
            ["error.sale_cannot_correct"] = "Only posted sales that have not been voided or replaced can be corrected.",
            ["error.purchase_items_required"] = "Add at least one purchase item.",
            ["error.purchase_duplicate_product"] = "Add each product only once per purchase.",
            ["error.purchase_supplier_required"] = "Choose an active supplier in this business.",
            ["error.purchase_products_unavailable"] = "One or more selected products are unavailable in this business.",
            ["error.purchase_line_required"] = "Every purchase line needs a description and unit.",
            ["error.purchase_line_vnd_invalid"] = "Purchase quantities must be positive and unit costs must be non-negative whole VND amounts.",
            ["error.purchase_line_invalid"] = "Purchase quantities must be positive and costs non-negative, with at most four decimal places.",
            ["error.purchase_total_positive"] = "Purchase total must be greater than zero.",
            ["error.purchase_initial_payment_vnd_invalid"] = "Initial payment cannot be negative, must be a whole VND amount, and cannot exceed the purchase total.",
            ["error.purchase_initial_payment_invalid"] = "Initial payment cannot be negative or exceed the purchase total.",
            ["error.purchase_cannot_receive_payments"] = "This purchase cannot receive payments.",
            ["error.purchase_void_active_payments"] = "A purchase with active payments cannot be voided. Reverse the payments first, or confirm void with payment reversal.",
            ["error.purchase_void_stock_sold"] = "Cannot void purchase: Product '{0}' has only {1} in stock, but {2} were received in this purchase. Some items have already been sold. Adjust sales or stock before voiding this purchase.",
            ["error.purchase_correct_stock_sold"] = "Cannot correct purchase: Product '{0}' has only {1} in stock, but {2} were received in this purchase. Some items have already been sold. Adjust sales or stock before correcting this purchase.",
            ["error.purchase_cannot_correct"] = "Only posted purchases that have not been voided or replaced can be corrected.",
            ["error.expense_category_required"] = "Expense category is required.",
            ["error.expense_amount_vnd_invalid"] = "Expense amount must be a positive whole VND amount.",
            ["error.expense_amount_invalid"] = "Expense amount must be positive with at most four decimal places.",
            ["error.expense_date_future"] = "Expense date cannot be in the future.",
            ["error.recurring_frequency_invalid"] = "Frequency must be daily, weekly, monthly, quarterly, or yearly.",
            ["error.stock_target_negative"] = "Target stock quantity cannot be negative.",
            ["error.stock_target_scale"] = "Target stock quantity may have at most four decimal places.",
            ["error.stock_adjustment_scale"] = "Adjustment quantity may have at most four decimal places.",
            ["error.stock_adjustment_zero"] = "Adjustment quantity cannot be zero.",
            ["error.stock_adjustment_reason_required"] = "Adjustment reason is required.",
            ["error.stock_adjustment_negative_result"] = "Stock cannot become negative. Current: {0}, Adjustment: {1}, Result: {2}.",
            ["error.password_too_short"] = "Password must be at least 12 characters long.",
            ["error.password_complexity"] = "Password must contain uppercase, lowercase, and numeric characters.",
            ["error.duplicate_company_name"] = "Company name already exists.",
            ["error.invalid_credentials"] = "Invalid email or password.",
            ["error.google_only_account"] = "This account was created with Google. Please sign in with Google or set a password in your account settings.",
            ["error.google_credential_required"] = "Google credential is required.",
            ["error.google_not_configured"] = "Google sign-in is not configured.",
            ["error.google_invalid_credential"] = "Invalid Google credential.",
            ["error.google_email_unverified"] = "Google account email is not verified.",
            ["error.google_link_requires_password"] = "Sign in with your password before linking this Google account.",
            ["error.google_linked_other"] = "This email is linked to another Google account.",
            ["error.google_identity_mismatch"] = "Google account identity does not match the linked user.",
            ["error.refresh_token_invalid"] = "Refresh token is invalid or expired.",
            ["error.current_password_required"] = "Current password is required.",
            ["error.current_password_incorrect"] = "Current password is incorrect.",
            ["error.business_name_required"] = "Business name is required.",
            ["error.currency_code_invalid"] = "A valid 3-letter currency code is required.",
            ["error.business_type_required"] = "Business type is required.",
            ["error.onboarding_already_complete"] = "Workspace setup is already complete. Use Settings to make changes.",
            ["error.onboarding_admin_only"] = "Only workspace administrators can complete workspace setup.",
            ["error.settings_admin_only"] = "Only workspace administrators can change workspace settings.",
            ["error.bank_account_name_too_long"] = "Bank account holder name must be 120 characters or fewer.",
            ["error.receipt_footer_too_long"] = "Receipt footer must be 300 characters or fewer.",
            ["error.invalid_date_range"] = "Start date must be on or before end date.",

            // Agent chat responses
            ["agent.new_conversation"] = "New conversation",
            ["agent.query_completed"] = "Data query completed.",
            ["agent.confirmed_and_executed"] = "Confirmed and executed: {0}",
            ["agent.action_cancelled"] = "Action cancelled.",
            ["agent.action_undone"] = "Action has been undone and changes reverted.",
            ["error.action_already_undone"] = "This action has already been undone.",
            ["error.undo_window_expired"] = "The 15-minute undo window has expired for this action.",
            ["agent.action_failed"] = "Could not perform action: {0}",
            ["agent.prepared_action"] = "I've prepared this action: **{0}**.\n\nPlease review the details in the card below, then confirm to complete it.",
            ["agent.need_info"] = "{0}\n\nPlease provide the missing details (e.g. name, price, or unit) in the card or chat so I can prepare the action for you."
        },

        ["vi"] = new(StringComparer.OrdinalIgnoreCase)
        {
            // Proposal summaries
            ["proposal.expense"] = "Ghi khoản chi {0} cho {1}?",
            ["proposal.debt_payment"] = "{0} hiện còn nợ {1}. Ghi nhận thanh toán {2}?",
            ["proposal.sale"] = "Ghi đơn bán {0} cho {1}?",
            ["proposal.create_customer"] = "Tạo khách hàng {0}?",
            ["proposal.create_customer_generic"] = "Tạo khách hàng mới?",
            ["proposal.create_product"] = "Tạo sản phẩm {0}?",
            ["proposal.create_product_generic"] = "Tạo sản phẩm mới?",
            ["proposal.create_multiple_products"] = "Tạo {0} sản phẩm ({1})?",
            ["proposal.create_supplier"] = "Tạo nhà cung cấp {0}?",
            ["proposal.create_supplier_generic"] = "Tạo nhà cung cấp mới?",
            ["proposal.update_customer"] = "Cập nhật khách hàng {0}?",
            ["proposal.archive_customer"] = "Lưu trữ khách hàng {0}?",
            ["proposal.update_product"] = "Cập nhật sản phẩm {0}?",
            ["proposal.archive_product"] = "Ngừng kinh doanh sản phẩm {0}?",
            ["proposal.update_supplier"] = "Cập nhật nhà cung cấp {0}?",
            ["proposal.archive_supplier"] = "Lưu trữ nhà cung cấp {0}?",
            ["proposal.purchase"] = "Ghi đơn nhập hàng {0} từ {1}?",
            ["proposal.supplier_payment"] = "Ghi nhận thanh toán {0} cho {1}?",
            ["proposal.void_sale"] = "Hủy đơn bán {0}?",
            ["proposal.void_purchase"] = "Hủy đơn nhập {0}?",
            ["proposal.update_settings"] = "Đổi tiền tệ sang {0}?",

            // Execution messages
            ["execution.expense"] = "✓ Đã ghi khoản chi {0} ({1}).",
            ["execution.debt_payment"] = "✓ Đã ghi nhận thanh toán. {0} hiện còn nợ {1}.",
            ["execution.sale"] = "✓ Đã ghi đơn bán. Tổng: {0}; còn lại: {1}.",
            ["execution.create_customer"] = "✓ Đã tạo khách hàng: {0}.",
            ["execution.create_product"] = "✓ Đã tạo sản phẩm: {0}.",
            ["execution.create_multiple_products"] = "✓ Đã tạo {0} sản phẩm: {1}.",
            ["execution.create_supplier"] = "✓ Đã tạo nhà cung cấp: {0}.",
            ["execution.update_customer"] = "✓ Đã cập nhật thông tin khách hàng: {0}.",
            ["execution.archive_customer"] = "✓ Đã lưu trữ khách hàng: {0}.",
            ["execution.update_product"] = "✓ Đã cập nhật sản phẩm: {0}.",
            ["execution.archive_product"] = "✓ Đã ngừng bán sản phẩm: {0}.",
            ["execution.update_supplier"] = "✓ Đã cập nhật nhà cung cấp: {0}.",
            ["execution.archive_supplier"] = "✓ Đã lưu trữ nhà cung cấp: {0}.",
            ["execution.purchase"] = "✓ Đã ghi đơn nhập hàng. Tổng: {0}; còn lại: {1}.",
            ["execution.supplier_payment"] = "✓ Đã ghi nhận thanh toán cho nhà cung cấp. Còn nợ: {0}.",
            ["execution.void_sale"] = "✓ Đã hủy đơn bán {0}.",
            ["execution.void_purchase"] = "✓ Đã hủy đơn nhập {0}.",
            ["execution.update_settings"] = "✓ Đã đổi tiền tệ sang {0}.",

            // Clarifications
            ["clarification.duplicate_candidate"] = "Danh sách sản phẩm đề xuất bị trùng tên: {0}.",
            ["clarification.unknown"] = "Chưa nhận diện được thao tác hỗ trợ. Bạn có thể thử ghi đơn bán, chi tiêu, hoặc thu nợ khách.",
            ["clarification.expense_amount"] = "Cần ghi số tiền bao nhiêu?",
            ["clarification.payment_sale_no_balance"] = "Đơn bán này không còn số dư nợ.",
            ["clarification.payment_amount"] = "Khách hàng đã thanh toán bao nhiêu?",
            ["clarification.payment_customer_not_found"] = "Không tìm thấy khách hàng này trong sổ sách. Vui lòng tạo mới hoặc chọn khách hàng trước.",
            ["clarification.payment_multiple_customers"] = "Tìm thấy nhiều khách hàng tương tự. Bạn muốn chọn ai?",
            ["clarification.payment_no_balance"] = "{0} hiện không còn nợ.",
            ["clarification.payment_amount_exceeds_balance"] = "{0} hiện còn nợ {1}, ít hơn số tiền thanh toán {2}.",
            ["clarification.payment_spans_multiple_sales"] = "Khoản thanh toán này trải dài trên nhiều đơn. Vui lòng mở lịch sử khách hàng để chọn đơn cần trả.",
            ["clarification.customer_already_exists"] = "Đã có khách hàng tên là {0}.",
            ["clarification.product_already_exists"] = "Đã có sản phẩm đang hoạt động tên là {0}.",
            ["clarification.supplier_already_exists"] = "Đã có nhà cung cấp tên là {0}.",
            ["clarification.supplier_payment_amount"] = "Bạn đã thanh toán cho nhà cung cấp bao nhiêu?",
            ["clarification.supplier_not_found"] = "Không tìm thấy nhà cung cấp này. Vui lòng tạo mới hoặc chọn nhà cung cấp trước.",
            ["clarification.supplier_multiple"] = "Tìm thấy nhiều nhà cung cấp tương tự. Bạn muốn chọn ai?",
            ["clarification.supplier_no_balance"] = "{0} hiện không còn số dư nợ.",
            ["clarification.supplier_amount_exceeds_balance"] = "{0} hiện còn nợ {1}, ít hơn số tiền thanh toán {2}.",
            ["clarification.purchase_no_supplier"] = "Đơn nhập này từ nhà cung cấp nào?",
            ["clarification.purchase_no_items"] = "Bạn đã nhập những mặt hàng nào?",
            ["clarification.sale_no_customer"] = "Đơn bán này cho khách hàng nào?",
            ["clarification.sale_no_items"] = "Bạn đã bán những mặt hàng nào?",
            ["clarification.void_sale_not_found"] = "Không tìm thấy đơn bán cần hủy.",
            ["clarification.void_purchase_not_found"] = "Không tìm thấy đơn nhập cần hủy.",

            // Errors & System Messages
            ["error.tell_tenvora"] = "Hãy cho Tenvora biết bạn muốn ghi nhận điều gì.",
            ["error.workspace_not_found"] = "Không tìm thấy cửa hàng.",
            ["error.action_not_found"] = "Không tìm thấy thao tác AI.",
            ["error.action_already_executed"] = "Thao tác này đã được thực hiện.",
            ["error.action_expired"] = "Đề xuất đã hết hạn. Vui lòng chuẩn bị lại.",
            ["error.unauthorized_action"] = "Chỉ quản trị viên hoặc quản lý vận hành mới có thể đề xuất thao tác này.",
            ["error.admin_only_action"] = "Chỉ quản trị viên cửa hàng mới có thể thực hiện thao tác này.",
            ["error.saved_result_unavailable"] = "Không tìm thấy kết quả thao tác đã lưu.",
            ["error.account_inactive"] = "Tài khoản của bạn đã bị vô hiệu hóa. Vui lòng liên hệ quản trị viên.",
            ["error.database_readiness_failed"] = "Kiểm tra kết nối cơ sở dữ liệu thất bại.",
            ["error.concurrency_conflict"] = "Bản ghi này vừa được cập nhật ở phiên khác. Vui lòng làm mới trang và thử lại.",
            ["error.duplicate_record"] = "Đã tồn tại một bản ghi trùng thông tin này.",
            ["error.linked_record"] = "Bản ghi này đang liên kết với dữ liệu kinh doanh khác và không thể thay đổi theo cách này.",
            ["error.value_too_long"] = "Một trong các giá trị đã nhập quá dài. Vui lòng rút ngắn và thử lại.",
            ["error.constraint_failed"] = "Thông tin nhập không đáp ứng quy tắc nghiệp vụ. Vui lòng kiểm tra lại.",
            ["error.data_conflict"] = "Cơ sở dữ liệu không thể lưu thay đổi do xung đột với dữ liệu hiện có.",
            ["error.unexpected"] = "Không thể hoàn tất yêu cầu lúc này. Vui lòng thử lại sau.",
            ["error.missing_product_name"] = "Thiếu tên sản phẩm.",
            ["error.price_negative"] = "Giá sản phẩm không được là số âm.",
            ["error.stock_negative"] = "Số lượng tồn kho không thể âm. Vui lòng kiểm tra lại tồn kho.",
            ["error.total_positive"] = "Tổng tiền giao dịch phải lớn hơn 0.",
            ["error.quantity_positive"] = "Số lượng mặt hàng phải lớn hơn 0.",
            ["error.payment_positive"] = "Số tiền thanh toán phải lớn hơn 0.",
            ["error.expense_positive"] = "Số tiền chi phí phải lớn hơn 0.",
            ["error.duplicate_sku"] = "Mã SKU này đã tồn tại cho một sản phẩm khác. Vui lòng chọn mã khác.",
            ["error.duplicate_sale_number"] = "Số hóa đơn này đã tồn tại trong hệ thống.",
            ["error.duplicate_purchase_number"] = "Mã đơn nhập hàng này đã tồn tại.",
            ["error.duplicate_email"] = "Địa chỉ email này đã được đăng ký.",
            ["error.duplicate_transaction"] = "Giao dịch này đã được ghi nhận trước đó. Vui lòng làm mới trang.",
            ["error.idempotency_key_invalid"] = "Mã xác nhận giao dịch không hợp lệ (tối đa 80 ký tự). Vui lòng thử lại.",
            ["error.idempotency_conflict_sale"] = "Yêu cầu này trùng mã với một đơn bán khác đã lưu trước đó. Vui lòng làm mới trang rồi thử lại.",
            ["error.idempotency_conflict_payment"] = "Yêu cầu này trùng mã với một khoản thanh toán khác đã lưu trước đó. Vui lòng làm mới trang rồi thử lại.",
            ["error.idempotency_conflict_purchase"] = "Yêu cầu này trùng mã với một đơn nhập hàng khác đã lưu trước đó. Vui lòng làm mới trang rồi thử lại.",
            ["error.idempotency_conflict_supplier_payment"] = "Yêu cầu này trùng mã với một khoản thanh toán nhà cung cấp khác đã lưu trước đó. Vui lòng làm mới trang rồi thử lại.",
            ["error.idempotency_conflict_expense"] = "Yêu cầu này trùng mã với một khoản chi khác đã lưu trước đó. Vui lòng làm mới trang rồi thử lại.",
            ["error.idempotency_conflict_stock_adjustment"] = "Yêu cầu này trùng mã với một lượt điều chỉnh kho khác đã lưu trước đó. Vui lòng làm mới trang rồi thử lại.",
            ["error.status_invalid"] = "Vui lòng chọn trạng thái Đang hoạt động hoặc Đã lưu trữ.",
            ["error.customer_not_found"] = "Không tìm thấy khách hàng.",
            ["error.product_not_found"] = "Không tìm thấy sản phẩm.",
            ["error.sale_not_found"] = "Không tìm thấy đơn bán.",
            ["error.payment_not_found_on_sale"] = "Không tìm thấy khoản thanh toán trong đơn bán này.",
            ["error.supplier_not_found"] = "Không tìm thấy nhà cung cấp.",
            ["error.purchase_not_found"] = "Không tìm thấy đơn nhập hàng.",
            ["error.supplier_payment_not_found"] = "Không tìm thấy khoản thanh toán trong đơn nhập này.",
            ["error.expense_not_found"] = "Không tìm thấy khoản chi.",
            ["error.recurring_expense_not_found"] = "Không tìm thấy mẫu chi phí định kỳ.",
            ["error.payment_batch_not_found"] = "Không tìm thấy đợt thanh toán này.",
            ["error.user_not_found"] = "Không tìm thấy tài khoản người dùng.",
            ["error.tenant_not_found"] = "Không tìm thấy cửa hàng.",
            ["error.customer_name_required"] = "Vui lòng nhập tên khách hàng.",
            ["error.supplier_name_required"] = "Vui lòng nhập tên nhà cung cấp.",
            ["error.product_name_required"] = "Vui lòng nhập tên sản phẩm.",
            ["error.product_unit_required"] = "Vui lòng nhập đơn vị tính cho sản phẩm.",
            ["error.product_price_vnd_invalid"] = "Giá bán không được âm và phải là số nguyên (VND).",
            ["error.product_price_invalid"] = "Giá bán không được âm và tối đa 4 chữ số thập phân.",
            ["error.product_cost_vnd_invalid"] = "Giá vốn không được âm và phải là số nguyên (VND).",
            ["error.product_cost_invalid"] = "Giá vốn không được âm và tối đa 4 chữ số thập phân.",
            ["error.product_stock_negative"] = "Số lượng tồn kho không được âm.",
            ["error.product_min_stock_negative"] = "Mức cảnh báo tồn kho tối thiểu không được âm.",
            ["error.sale_items_required"] = "Vui lòng thêm ít nhất một sản phẩm vào đơn bán.",
            ["error.sale_duplicate_product"] = "Mỗi sản phẩm chỉ nên xuất hiện một dòng trong đơn bán.",
            ["error.sale_customer_required"] = "Vui lòng chọn khách hàng đang hoạt động.",
            ["error.sale_products_unavailable"] = "Một hoặc nhiều sản phẩm hiện không khả dụng.",
            ["error.sale_currency_mismatch"] = "Tất cả sản phẩm phải dùng cùng đơn vị tiền tệ của cửa hàng.",
            ["error.quantity_scale_invalid"] = "Số lượng phải lớn hơn 0 và tối đa 4 chữ số thập phân.",
            ["error.insufficient_stock"] = "Sản phẩm '{0}' không đủ tồn kho (hiện còn {1}, cần bán {2}).",
            ["error.unit_price_vnd_invalid"] = "Đơn giá không được âm và phải là số nguyên (VND).",
            ["error.unit_price_invalid"] = "Đơn giá không được âm và tối đa 4 chữ số thập phân.",
            ["error.sale_total_positive"] = "Tổng tiền đơn bán phải lớn hơn 0.",
            ["error.sale_discount_vnd_invalid"] = "Số tiền giảm giá không được âm, phải là số nguyên (VND) và nhỏ hơn tạm tính đơn hàng.",
            ["error.sale_discount_invalid"] = "Số tiền giảm giá không được âm và phải nhỏ hơn tạm tính đơn hàng.",
            ["error.sale_return_items_required"] = "Vui lòng chọn ít nhất một mặt hàng để trả lại.",
            ["error.sale_return_duplicate_item"] = "Mỗi dòng sản phẩm chỉ nên xuất hiện một lần trong phiếu trả hàng.",
            ["error.sale_return_not_posted"] = "Chỉ có thể trả hàng cho các đơn bán đang hoạt động.",
            ["error.sale_return_item_not_found"] = "Một hoặc nhiều mặt hàng đã chọn không thuộc đơn bán này.",
            ["error.sale_return_qty_exceeds_returnable"] = "Số lượng trả lại của '{0}' vượt quá số lượng còn có thể trả (còn lại {1}).",
            ["error.sale_return_total_exceeds_balance"] = "Giá trị trả hàng không thể vượt quá số tiền còn có thể trả của đơn ({0}).",
            ["error.sale_return_total_positive"] = "Giá trị trả hàng phải lớn hơn 0.",
            ["error.idempotency_conflict_sale_return"] = "Yêu cầu trả hàng này bị trùng mã với một phiếu trả hàng khác.",
            ["error.sale_initial_payment_vnd_invalid"] = "Số tiền khách trả trước không được âm, phải là số nguyên (VND) và không vượt quá tổng đơn.",
            ["error.sale_initial_payment_invalid"] = "Số tiền khách trả trước không được âm và không vượt quá tổng đơn.",
            ["error.walkin_paid_in_full"] = "Đơn khách lẻ cần thanh toán đủ ngay. Vui lòng chọn khách hàng có tên để ghi nợ hoặc trả một phần.",
            ["error.sale_cannot_receive_payments"] = "Đơn bán này hiện không thể ghi nhận thêm thanh toán.",
            ["error.payment_amount_vnd_invalid"] = "Số tiền thanh toán phải lớn hơn 0 và là số nguyên (VND).",
            ["error.payment_amount_invalid"] = "Số tiền thanh toán phải lớn hơn 0 và tối đa 4 chữ số thập phân.",
            ["error.payment_exceeds_sale_balance"] = "Số tiền thu không thể vượt quá số nợ còn lại của đơn ({0}).",
            ["error.payment_exceeds_total_balance"] = "Số tiền thanh toán không thể vượt quá tổng công nợ hiện tại ({0}).",
            ["error.customer_no_outstanding_balance"] = "Khách hàng này hiện không còn công nợ.",
            ["error.supplier_no_outstanding_balance"] = "Cửa hàng hiện không còn nợ nhà cung cấp này.",
            ["error.payment_already_reversed"] = "Khoản thanh toán này đã được hoàn tác trước đó.",
            ["error.payment_batch_already_reversed"] = "Tất cả các khoản thanh toán trong đợt này đã được hoàn tác trước đó.",
            ["error.sale_void_active_payments"] = "Đơn bán đang có khoản thanh toán. Vui lòng hoàn tác thanh toán trước, hoặc chọn huỷ đơn kèm hoàn tác thanh toán.",
            ["error.sale_has_returns"] = "Đơn bán này đã có phiếu trả hàng nên không thể huỷ hoặc chỉnh sửa.",
            ["error.sale_cannot_correct"] = "Chỉ có thể sửa các đơn bán đang hoạt động và chưa bị huỷ hoặc thay thế.",
            ["error.purchase_items_required"] = "Vui lòng thêm ít nhất một sản phẩm vào đơn nhập.",
            ["error.purchase_duplicate_product"] = "Mỗi sản phẩm chỉ nên xuất hiện một dòng trong đơn nhập.",
            ["error.purchase_supplier_required"] = "Vui lòng chọn nhà cung cấp đang hoạt động.",
            ["error.purchase_products_unavailable"] = "Một hoặc nhiều sản phẩm đã chọn hiện không khả dụng.",
            ["error.purchase_line_required"] = "Mỗi dòng nhập hàng cần có tên hàng và đơn vị tính.",
            ["error.purchase_line_vnd_invalid"] = "Số lượng nhập phải lớn hơn 0 và giá nhập không được âm (số nguyên VND).",
            ["error.purchase_line_invalid"] = "Số lượng nhập phải lớn hơn 0 và giá nhập không được âm (tối đa 4 chữ số thập phân).",
            ["error.purchase_total_positive"] = "Tổng tiền đơn nhập phải lớn hơn 0.",
            ["error.purchase_initial_payment_vnd_invalid"] = "Số tiền trả trước không được âm, phải là số nguyên (VND) và không vượt quá tổng đơn nhập.",
            ["error.purchase_initial_payment_invalid"] = "Số tiền trả trước không được âm và không vượt quá tổng đơn nhập.",
            ["error.purchase_cannot_receive_payments"] = "Đơn nhập này hiện không thể ghi nhận thêm thanh toán.",
            ["error.purchase_void_active_payments"] = "Đơn nhập đang có khoản thanh toán. Vui lòng hoàn tác thanh toán trước, hoặc chọn huỷ đơn kèm hoàn tác thanh toán.",
            ["error.purchase_void_stock_sold"] = "Không thể huỷ đơn nhập vì sản phẩm '{0}' chỉ còn {1} trong kho (đơn nhập này có {2}, một phần đã bán ra). Vui lòng điều chỉnh đơn bán hoặc tồn kho trước.",
            ["error.purchase_correct_stock_sold"] = "Không thể sửa đơn nhập vì sản phẩm '{0}' chỉ còn {1} trong kho (đơn nhập này có {2}, một phần đã bán ra). Vui lòng điều chỉnh đơn bán hoặc tồn kho trước.",
            ["error.purchase_cannot_correct"] = "Chỉ có thể sửa các đơn nhập đang hoạt động và chưa bị huỷ hoặc thay thế.",
            ["error.expense_category_required"] = "Vui lòng chọn hoặc nhập danh mục chi phí.",
            ["error.expense_amount_vnd_invalid"] = "Số tiền chi phải lớn hơn 0 và là số nguyên (VND).",
            ["error.expense_amount_invalid"] = "Số tiền chi phải lớn hơn 0 và tối đa 4 chữ số thập phân.",
            ["error.expense_date_future"] = "Ngày chi không thể nằm trong tương lai.",
            ["error.recurring_frequency_invalid"] = "Chu kỳ lặp phải là hằng ngày, hằng tuần, hằng tháng, hằng quý hoặc hằng năm.",
            ["error.stock_target_negative"] = "Số lượng tồn kho mục tiêu không được âm.",
            ["error.stock_target_scale"] = "Số lượng tồn kho mục tiêu tối đa 4 chữ số thập phân.",
            ["error.stock_adjustment_scale"] = "Số lượng điều chỉnh tối đa 4 chữ số thập phân.",
            ["error.stock_adjustment_zero"] = "Số lượng điều chỉnh không được bằng 0.",
            ["error.stock_adjustment_reason_required"] = "Vui lòng chọn lý do điều chỉnh kho.",
            ["error.stock_adjustment_negative_result"] = "Tồn kho không thể bị âm (hiện tại: {0}, điều chỉnh: {1}, kết quả: {2}).",
            ["error.password_too_short"] = "Mật khẩu cần có ít nhất 12 ký tự.",
            ["error.password_complexity"] = "Mật khẩu cần có chữ hoa, chữ thường và chữ số.",
            ["error.duplicate_company_name"] = "Tên cửa hàng này đã được sử dụng. Vui lòng chọn tên khác.",
            ["error.invalid_credentials"] = "Email hoặc mật khẩu không chính xác.",
            ["error.google_only_account"] = "Tài khoản này được tạo bằng Google. Vui lòng đăng nhập bằng Google hoặc đặt mật khẩu trong phần Cài đặt.",
            ["error.google_credential_required"] = "Thiếu thông tin xác thực Google.",
            ["error.google_not_configured"] = "Đăng nhập Google hiện chưa được cấu hình.",
            ["error.google_invalid_credential"] = "Thông tin xác thực Google không hợp lệ.",
            ["error.google_email_unverified"] = "Email tài khoản Google chưa được xác minh.",
            ["error.google_link_requires_password"] = "Vui lòng đăng nhập bằng mật khẩu trước khi liên kết tài khoản Google này.",
            ["error.google_linked_other"] = "Email này đã được liên kết với một tài khoản Google khác.",
            ["error.google_identity_mismatch"] = "Tài khoản Google không khớp với tài khoản đã liên kết.",
            ["error.refresh_token_invalid"] = "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.",
            ["error.current_password_required"] = "Vui lòng nhập mật khẩu hiện tại.",
            ["error.current_password_incorrect"] = "Mật khẩu hiện tại không đúng.",
            ["error.business_name_required"] = "Vui lòng nhập tên cửa hàng.",
            ["error.currency_code_invalid"] = "Vui lòng nhập mã tiền tệ hợp lệ gồm 3 chữ cái (ví dụ: VND, USD).",
            ["error.business_type_required"] = "Vui lòng chọn loại hình kinh doanh.",
            ["error.onboarding_already_complete"] = "Cửa hàng đã hoàn tất thiết lập ban đầu. Bạn có thể thay đổi trong phần Cài đặt.",
            ["error.onboarding_admin_only"] = "Chỉ quản trị viên cửa hàng mới có thể hoàn tất thiết lập ban đầu.",
            ["error.settings_admin_only"] = "Chỉ quản trị viên cửa hàng mới có thể thay đổi cài đặt cửa hàng.",
            ["error.bank_account_name_too_long"] = "Tên chủ tài khoản không được vượt quá 120 ký tự.",
            ["error.receipt_footer_too_long"] = "Lời nhắn cuối phiếu bán hàng không được vượt quá 300 ký tự.",

            // Agent chat responses
            ["agent.new_conversation"] = "Cuộc trò chuyện mới",
            ["agent.query_completed"] = "Đã hoàn tất truy vấn dữ liệu.",
            ["agent.confirmed_and_executed"] = "Đã xác nhận và thực hiện: {0}",
            ["agent.action_cancelled"] = "Đã hủy thao tác.",
            ["agent.action_undone"] = "Thao tác đã được hoàn tác và dữ liệu đã được phục hồi.",
            ["error.action_already_undone"] = "Thao tác này đã được hoàn tác trước đó.",
            ["error.invalid_date_range"] = "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.",
            ["error.undo_window_expired"] = "Đã hết thời hạn hoàn tác 15 phút cho thao tác này.",
            ["agent.action_failed"] = "Không thể thực hiện: {0}",
            ["agent.prepared_action"] = "Tôi đã chuẩn bị thao tác: **{0}**.\n\nVui lòng kiểm tra chi tiết trên thẻ bên dưới rồi xác nhận để hoàn tất.",
            ["agent.need_info"] = "{0}\n\nBạn vui lòng cho biết thêm thông tin (ví dụ: tên, giá bán, hoặc đơn vị tính) bằng cách nhập trực tiếp vào thẻ hoặc gửi tin nhắn để tôi chuẩn bị thao tác."
        },

        ["es"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["proposal.expense"] = "¿Registrar {0} para {1}?",
            ["proposal.debt_payment"] = "{0} debe actualmente {1}. ¿Registrar un pago de {2}?",
            ["proposal.sale"] = "¿Registrar una venta de {0} a {1}?",
            ["proposal.create_customer"] = "¿Crear cliente {0}?",
            ["proposal.create_customer_generic"] = "¿Crear un cliente?",
            ["proposal.create_product"] = "¿Crear producto {0}?",
            ["proposal.create_product_generic"] = "¿Crear un producto?",
            ["proposal.create_supplier"] = "¿Crear proveedor {0}?",
            ["proposal.create_supplier_generic"] = "¿Crear un proveedor?",
            ["execution.expense"] = "Gasto registrado: {0} para {1}.",
            ["execution.debt_payment"] = "Pago registrado. {0} ahora debe {1}.",
            ["execution.sale"] = "Venta registrada. Total: {0}; restante: {1}.",
            ["execution.create_customer"] = "Cliente creado: {0}.",
            ["execution.create_product"] = "Producto creado: {0}.",
            ["agent.confirmed_and_executed"] = "Confirmado y ejecutado: {0}",
            ["agent.action_cancelled"] = "Operación cancelada.",
            ["error.invalid_date_range"] = "La fecha de inicio debe ser anterior o igual a la fecha de fin.",
            ["error.concurrency_conflict"] = "Este registro fue actualizado en otra sesión. Recarga e inténtalo de nuevo.",
            ["error.sale_has_returns"] = "Esta venta ya tiene devoluciones registradas y no se puede anular ni editar."
        },

        ["fr"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["proposal.expense"] = "Enregistrer {0} pour {1} ?",
            ["proposal.debt_payment"] = "{0} doit actuellement {1}. Enregistrer un paiement de {2} ?",
            ["proposal.sale"] = "Enregistrer une vente de {0} à {1} ?",
            ["proposal.create_customer"] = "Créer le client {0} ?",
            ["proposal.create_customer_generic"] = "Créer un client ?",
            ["proposal.create_product"] = "Créer le produit {0} ?",
            ["proposal.create_product_generic"] = "Créer un produit ?",
            ["execution.expense"] = "Dépense enregistrée : {0} pour {1}.",
            ["execution.debt_payment"] = "Paiement enregistré. {0} doit maintenant {1}.",
            ["execution.sale"] = "Vente enregistrée. Total : {0} ; restant : {1}.",
            ["execution.create_customer"] = "Client créé : {0}.",
            ["execution.create_product"] = "Produit créé : {0}.",
            ["agent.confirmed_and_executed"] = "Confirmé et exécuté : {0}",
            ["agent.action_cancelled"] = "Opération annulée.",
            ["error.invalid_date_range"] = "La date de début doit être antérieure ou égale à la date de fin.",
            ["error.concurrency_conflict"] = "Cet enregistrement a été modifié dans une autre session. Actualisez et réessayez.",
            ["error.sale_has_returns"] = "Cette vente comporte déjà des retours enregistrés et ne peut pas être annulée ni modifiée."
        },

        ["de"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["proposal.expense"] = "{0} für {1} erfassen?",
            ["proposal.debt_payment"] = "{0} schuldet derzeit {1}. Zahlung von {2} erfassen?",
            ["proposal.sale"] = "Verkauf über {0} an {1} erfassen?",
            ["proposal.create_customer"] = "Kunde {0} erstellen?",
            ["proposal.create_customer_generic"] = "Kunde erstellen?",
            ["proposal.create_product"] = "Produkt {0} erstellen?",
            ["proposal.create_product_generic"] = "Produkt erstellen?",
            ["execution.expense"] = "Ausgabe erfasst: {0} für {1}.",
            ["execution.debt_payment"] = "Zahlung erfasst. {0} schuldet jetzt {1}.",
            ["execution.sale"] = "Verkauf erfasst. Gesamt: {0}; verbleibend: {1}.",
            ["execution.create_customer"] = "Kunde erstellt: {0}.",
            ["execution.create_product"] = "Produkt erstellt: {0}.",
            ["agent.confirmed_and_executed"] = "Bestätigt und ausgeführt: {0}",
            ["agent.action_cancelled"] = "Vorgang abgebrochen.",
            ["error.invalid_date_range"] = "Das Startdatum muss vor oder am Enddatum liegen.",
            ["error.concurrency_conflict"] = "Dieser Datensatz wurde in einer anderen Sitzung aktualisiert. Bitte neu laden und erneut versuchen.",
            ["error.sale_has_returns"] = "Für diesen Verkauf wurden bereits Rückgaben erfasst; er kann nicht storniert oder bearbeitet werden."
        },

        ["pt-BR"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["proposal.expense"] = "Registrar {0} para {1}?",
            ["proposal.debt_payment"] = "{0} deve atualmente {1}. Registrar um pagamento de {2}?",
            ["proposal.sale"] = "Registrar uma venda de {0} para {1}?",
            ["proposal.create_customer"] = "Criar cliente {0}?",
            ["proposal.create_customer_generic"] = "Criar um cliente?",
            ["proposal.create_product"] = "Criar produto {0}?",
            ["proposal.create_product_generic"] = "Criar um produto?",
            ["execution.expense"] = "Despesa registrada: {0} para {1}.",
            ["execution.debt_payment"] = "Pagamento registrado. {0} agora deve {1}.",
            ["execution.sale"] = "Venda registrada. Total: {0}; restante: {1}.",
            ["execution.create_customer"] = "Cliente criado: {0}.",
            ["execution.create_product"] = "Produto criado: {0}.",
            ["agent.confirmed_and_executed"] = "Confirmado e executado: {0}",
            ["agent.action_cancelled"] = "Ação cancelada.",
            ["error.invalid_date_range"] = "A data inicial deve ser anterior ou igual à data final.",
            ["error.concurrency_conflict"] = "Este registro foi atualizado em outra sessão. Atualize e tente novamente.",
            ["error.sale_has_returns"] = "Esta venda já possui devoluções registradas e não pode ser cancelada nem editada."
        },

        ["id"] = new(StringComparer.OrdinalIgnoreCase)
        {
            ["proposal.expense"] = "Catat {0} untuk {1}?",
            ["proposal.debt_payment"] = "{0} saat ini berutang {1}. Catat pembayaran sebesar {2}?",
            ["proposal.sale"] = "Catat penjualan {0} ke {1}?",
            ["proposal.create_customer"] = "Buat pelanggan {0}?",
            ["proposal.create_customer_generic"] = "Buat pelanggan baru?",
            ["proposal.create_product"] = "Buat produk {0}?",
            ["proposal.create_product_generic"] = "Buat produk baru?",
            ["execution.expense"] = "Pengeluaran dicatat: {0} untuk {1}.",
            ["execution.debt_payment"] = "Pembayaran dicatat. {0} sekarang berutang {1}.",
            ["execution.sale"] = "Penjualan dicatat. Total: {0}; sisa: {1}.",
            ["execution.create_customer"] = "Pelanggan dibuat: {0}.",
            ["execution.create_product"] = "Produk dibuat: {0}.",
            ["agent.confirmed_and_executed"] = "Dikonfirmasi dan dijalankan: {0}",
            ["agent.action_cancelled"] = "Tindakan dibatalkan.",
            ["error.invalid_date_range"] = "Tanggal mulai harus sebelum atau sama dengan tanggal akhir.",
            ["error.concurrency_conflict"] = "Catatan ini baru saja diperbarui dari sesi lain. Muat ulang lalu coba lagi.",
            ["error.sale_has_returns"] = "Penjualan ini sudah memiliki retur yang tercatat sehingga tidak dapat dibatalkan atau diubah."
        }
    };

    private readonly Microsoft.AspNetCore.Http.IHttpContextAccessor? _httpContextAccessor;

    public AppLocalizer(Microsoft.AspNetCore.Http.IHttpContextAccessor? httpContextAccessor = null)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public string CurrentCultureCode
    {
        get
        {
            var header = _httpContextAccessor?.HttpContext?.Request?.Headers["Accept-Language"].ToString();
            if (!string.IsNullOrWhiteSpace(header))
            {
                var primary = header.Split(',', ';')[0].Trim();
                var norm = NormalizeCulture(primary);
                if (norm != DefaultCulture || primary.StartsWith("en", StringComparison.OrdinalIgnoreCase))
                    return norm;
            }
            return NormalizeCulture(CultureInfo.CurrentUICulture.Name);
        }
    }

    public static string NormalizeCulture(string? cultureCode)
    {
        if (string.IsNullOrWhiteSpace(cultureCode)) return DefaultCulture;
        var trimmed = cultureCode.Trim();
        if (trimmed.StartsWith("vi", StringComparison.OrdinalIgnoreCase)) return "vi";
        if (trimmed.StartsWith("es", StringComparison.OrdinalIgnoreCase)) return "es";
        if (trimmed.StartsWith("fr", StringComparison.OrdinalIgnoreCase)) return "fr";
        if (trimmed.StartsWith("de", StringComparison.OrdinalIgnoreCase)) return "de";
        if (trimmed.Equals("pt-BR", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("pt", StringComparison.OrdinalIgnoreCase)) return "pt-BR";
        if (trimmed.StartsWith("id", StringComparison.OrdinalIgnoreCase)) return "id";
        return DefaultCulture;
    }

    public string GetString(string key, params object[] args)
    {
        return GetStringForCulture(CurrentCultureCode, key, args);
    }

    public string GetStringForCulture(string cultureCode, string key, params object[] args)
    {
        var normalized = NormalizeCulture(cultureCode);
        if (Catalogs.TryGetValue(normalized, out var catalog) && catalog.TryGetValue(key, out var format))
        {
            return args.Length > 0 ? SafeFormat(format, args) : format;
        }

        // Fallback to English
        if (Catalogs.TryGetValue(DefaultCulture, out var defaultCatalog) && defaultCatalog.TryGetValue(key, out var defaultFormat))
        {
            return args.Length > 0 ? SafeFormat(defaultFormat, args) : defaultFormat;
        }

        return key;
    }

    public string GetProposalSummary(string intent, params object[] args)
    {
        var key = $"proposal.{intent}";
        return GetString(key, args);
    }

    public string GetProposalSummaryForCulture(string cultureCode, string intent, params object[] args)
    {
        var key = $"proposal.{intent}";
        return GetStringForCulture(cultureCode, key, args);
    }

    public string GetExecutionMessage(string intent, params object[] args)
    {
        var key = $"execution.{intent}";
        return GetString(key, args);
    }

    public string GetExecutionMessageForCulture(string cultureCode, string intent, params object[] args)
    {
        var key = $"execution.{intent}";
        return GetStringForCulture(cultureCode, key, args);
    }

    public string GetClarification(string key, params object[] args)
    {
        var fullKey = key.StartsWith("clarification.") ? key : $"clarification.{key}";
        return GetString(fullKey, args);
    }

    private static string SafeFormat(string format, object[] args)
    {
        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, args);
        }
        catch
        {
            return format;
        }
    }
}
