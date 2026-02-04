using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using WebApplication10.Models;

namespace WebApplication10.Controllers
{
    [Authorize]
    public class AttendancesController : Controller
    {
        private readonly Attendance2Context _context;

        public AttendancesController(Attendance2Context context)
        {
            _context = context;
        }

        // --- ADMIN ACTION: View Pending Requests ---
        [Authorize(Policy = "Management")]
        public async Task<IActionResult> Pending()
        {
            var pendingRequests = await _context.Attendances
                .Include(a => a.Employee)
                .Include(a => a.Project)
                .Where(a => a.Status == "Pending")
                .ToListAsync();

            return View(pendingRequests);
        }

        // --- EMPLOYEE ACTION: Create (With Auto-Approval Logic) ---
        [Authorize(Roles = "Employee")]
        public IActionResult Create()
        {
            var userId = GetCurrentUserId();

            // Limit projects to only those assigned to the employee
            var assignedProjects = _context.ProjectAssignments
                .Where(pa => pa.EmployeeId == userId)
                .Select(pa => pa.Project);

            ViewData["ProjectId"] = new SelectList(assignedProjects, "ProjectId", "ProjectName");
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> Create([Bind("ProjectId,AttendanceDate,HoursWorked")] Attendance attendance)
        {
            var userId = GetCurrentUserId();
            attendance.EmployeeId = userId;

            if (ModelState.IsValid)
            {
                // 1. Check if the Project Code matches (Is the employee assigned to this project?)
                bool isAssigned = await _context.ProjectAssignments
                    .AnyAsync(pa => pa.EmployeeId == userId && pa.ProjectId == attendance.ProjectId);

                // 2. Check for Leave Request conflict on the same date
                bool hasLeave = await _context.LeaveRequests
                    .AnyAsync(l => l.EmployeeId == userId
                                && l.Status != "Rejected"
                                && attendance.AttendanceDate >= l.StartDate
                                && attendance.AttendanceDate <= l.EndDate);

                // AUTO-APPROVAL LOGIC
                // (Matches project assigned AND no leave request found)
                attendance.Status = (isAssigned && !hasLeave) ? "Approved" : "Pending";
                attendance.CreatedAt = DateTime.Now;

                _context.Add(attendance);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(attendance);
        }

        // --- EMPLOYEE ACTION: Update/Delete ---
        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var userId = GetCurrentUserId();
            var attendance = await _context.Attendances
                .FirstOrDefaultAsync(a => a.AttendanceId == id && a.EmployeeId == userId);

            if (attendance == null) return NotFound();

            return View(attendance);
        }

        private int GetCurrentUserId()
        {
            return int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier));
        }
    }
}