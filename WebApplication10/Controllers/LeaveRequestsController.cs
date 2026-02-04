using System.Linq;
using System.Security.Claims; // Needed to get the current Admin's ID
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using WebApplication10.Models;

namespace WebApplication10.Controllers
{
    [Authorize]
    [Authorize]
    public class LeaveRequestsController : Controller
    {
        private readonly Attendance2Context _context;

        public LeaveRequestsController(Attendance2Context context)
        {
            _context = context;
        }


        // --- VIEW TEAM PENDING REQUESTS ---
        public async Task<IActionResult> TeamPending()
        {
            var managerId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier));

            // Get requests only for employees who report to this manager
            var teamRequests = await _context.LeaveRequests
                .Include(l => l.Employee)
                .Where(l => l.Employee.ManagerId == managerId && l.Status == "Pending")
                .ToListAsync();

            return View(teamRequests);
        }

        // --- APPROVE / REJECT ACTION ---
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProcessRequest(int id, string decision)
        {
            var managerId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier));

            // Find the request and verify the manager has authority over this employee
            var leaveRequest = await _context.LeaveRequests
                .Include(l => l.Employee)
                .FirstOrDefaultAsync(l => l.LeaveId == id && l.Employee.ManagerId == managerId);

            if (leaveRequest == null)
            {
                return Forbid(); // You aren't this person's manager!
            }

            // Update status and record who approved it
            leaveRequest.Status = (decision == "Approve") ? "Approved" : "Rejected";
            leaveRequest.ApprovedBy = managerId;

            _context.Update(leaveRequest);
            await _context.SaveChangesAsync();

            return RedirectToAction(nameof(TeamPending));
        }

        // --- ADMIN ACTION: View Pending Leave Requests ---
        [Authorize(Policy = "Management")]
        public async Task<IActionResult> Pending()
        {
            var pending = await _context.LeaveRequests
                .Include(l => l.Employee)
                .Where(l => l.Status == "Pending")
                .OrderBy(l => l.StartDate)
                .ToListAsync();
            return View(pending);
        }

        // --- EMPLOYEE ACTION: Manage Own Leave ---
        [Authorize(Roles = "Employee")]
        public IActionResult Create() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> Create([Bind("StartDate,EndDate,LeaveType,Comments")] LeaveRequest leaveRequest)
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier));
            leaveRequest.EmployeeId = userId;
            leaveRequest.Status = "Pending";

            if (ModelState.IsValid)
            {
                _context.Add(leaveRequest);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(leaveRequest);
        }

        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> Edit(int? id)
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier));
            var leaveRequest = await _context.LeaveRequests
                .FirstOrDefaultAsync(l => l.LeaveId == id && l.EmployeeId == userId);

            if (leaveRequest == null || leaveRequest.Status != "Pending")
                return BadRequest("You can only edit your own pending requests.");

            return View(leaveRequest);
        }
        [Authorize]
        public async Task<IActionResult> ProjectReport(string period = "day")
        {
            var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier));
            var isAdmin = User.IsInRole("Administrator");

            // 1. Determine Scope
            IQueryable<Attendance> query = _context.Attendances
                .Include(a => a.Employee)
                .Include(a => a.Project);

            if (!isAdmin)
            {
                // Manager check: Get IDs of employees who report to this user
                var subordinates = await _context.Employees
                    .Where(e => e.ManagerId == userId)
                    .Select(e => e.EmployeeId)
                    .ToListAsync();

                if (!subordinates.Any()) return Forbid(); // Not a manager

                query = query.Where(a => subordinates.Contains(a.EmployeeId));
            }

            // 2. Apply Time Filter
            var today = DateTime.Today;
            query = period.ToLower() switch
            {
                "day" => query.Where(a => Convert.ToDateTime(a.AttendanceDate) == today),
                "week" => query.Where(a => Convert.ToDateTime(a.AttendanceDate) >= today.AddDays(-7)),
                "month" => query.Where(a => Convert.ToDateTime(a.AttendanceDate) >= today.AddDays(-30)),
                _ => query.Where(a => Convert.ToDateTime(a.AttendanceDate) == today)
            };

            ViewBag.Period = period;
            return View(await query.ToListAsync());
        }
    }
}