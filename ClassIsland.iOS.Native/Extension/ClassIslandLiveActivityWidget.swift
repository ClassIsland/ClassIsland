import ActivityKit
import Foundation
import SwiftUI
import UIKit
import WidgetKit

private let activityAccent = Color(red: 0.54, green: 0.83, blue: 1)
private let activitySecondary = Color(red: 0.64, green: 0.69, blue: 0.74)

private enum ActivityLayout {
    static let rowSpacing: CGFloat = 8
    static let islandPadding: CGFloat = 8
}

struct ClassIslandLiveActivityWidget: Widget {
    var body: some WidgetConfiguration {
        ActivityConfiguration(for: ClassIslandActivityAttributes.self) { context in
            ClassIslandLockScreenView(state: context.state, isStale: context.classIslandIsStale)
                .widgetURL(context.state.deepLinkURL)
                .activityBackgroundTint(Color(red: 0.035, green: 0.055, blue: 0.07).opacity(0.94))
                .activitySystemActionForegroundColor(.white)
        } dynamicIsland: { context in
            let state = context.state
            let isStale = context.classIslandIsStale
            let rows = isStale ? [] : state.expandedRows
            let visible = rows.flatMap { $0 }
            let hasSchedule = visible.contains { $0.kind == "schedule" && !$0.text.isEmpty }
            let hasCourseTimer = visible.contains { $0.kind == "countdown" && $0.targetTime == nil }

            return DynamicIsland {
                DynamicIslandExpandedRegion(.leading) {
                    VStack(alignment: .leading, spacing: 1) {
                        ClassIslandPhaseLabel(state: state, isStale: isStale)
                        if !isStale, state.components != nil, !hasSchedule, let name = state.subjectName {
                            Text(name).font(.headline).foregroundStyle(.white)
                                .lineLimit(1).minimumScaleFactor(0.8)
                        }
                    }
                    .padding(.leading, ActivityLayout.islandPadding)
                }
                DynamicIslandExpandedRegion(.trailing) {
                    if !isStale && !hasCourseTimer, let range = state.timerRange {
                        ClassIslandTimer(state: state, range: range, compact: true)
                            .padding(.trailing, ActivityLayout.islandPadding)
                    }
                }
                DynamicIslandExpandedRegion(.bottom) {
                    VStack(alignment: .leading, spacing: ActivityLayout.rowSpacing) {
                        if isStale {
                            ClassIslandStaleNotice(state: state)
                        } else if state.components == nil {
                            ClassIslandLessonSummary(state: state, onLockScreen: false)
                        } else if !rows.isEmpty {
                            ClassIslandExpandedComponents(rows: rows, state: state)
                        }
                    }
                    .foregroundStyle(.white)
                    .frame(maxWidth: .infinity, alignment: .leading)
                    .padding(.horizontal, ActivityLayout.islandPadding)
                    .padding(.vertical, ActivityLayout.islandPadding)
                }
            } compactLeading: {
                if isStale {
                    Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.orange)
                } else {
                    HStack(spacing: 3) {
                        ClassIslandPhaseIcon(state: state, size: 16)
                        if state.timerRange != nil, state.compactName != nil {
                            ClassIslandCompactName(state: state)
                        }
                    }
                    .accessibilityElement(children: .ignore)
                    .accessibilityLabel(state.accessibleTitle)
                }
            } compactTrailing: {
                if isStale {
                    Text("待更新").font(.caption2.weight(.medium)).foregroundStyle(.orange)
                } else if let range = state.timerRange {
                    ClassIslandTimerDigits(range: range)
                        .font(.system(size: 13, weight: .semibold, design: .rounded))
                        .frame(width: 48, alignment: .trailing)
                        .accessibilityLabel(Text(state.timerLabel) + Text(timerInterval: range, countsDown: true))
                } else if state.compactName != nil {
                    ClassIslandCompactName(state: state)
                } else {
                    Text(state.phase.displayName).font(.caption2).foregroundStyle(activityAccent)
                }
            } minimal: {
                if isStale {
                    Image(systemName: "exclamationmark.triangle.fill").foregroundStyle(.orange)
                        .accessibilityLabel("课表待更新")
                } else if state.phase == .onClass, let range = state.progressRange {
                    ProgressView(timerInterval: range, countsDown: false) {
                        EmptyView()
                    } currentValueLabel: {
                        EmptyView()
                    }
                    .progressViewStyle(.circular)
                    .tint(activityAccent)
                    .frame(width: 28, height: 28)
                    .overlay { ClassIslandPhaseIcon(state: state, size: 14) }
                    .accessibilityLabel(state.accessibleTitle)
                } else {
                    ClassIslandPhaseIcon(state: state, size: 20)
                        .accessibilityElement(children: .ignore)
                        .accessibilityLabel(state.accessibleTitle)
                }
            }
            .widgetURL(state.deepLinkURL)
            .keylineTint(activityAccent)
        }
    }
}

private struct ClassIslandPhaseIcon: View {
    let state: ClassIslandActivityAttributes.ContentState
    let size: CGFloat

    var body: some View {
        if state.phase == .onClass {
            ClassIslandLessonIcon(encodedImage: state.details?.iconPngBase64, size: size)
        } else {
            Image(systemName: state.phase.symbolName)
                .font(.system(size: size, weight: .medium))
                .foregroundStyle(activityAccent)
        }
    }
}

private struct ClassIslandCompactName: View {
    let state: ClassIslandActivityAttributes.ContentState

    var body: some View {
        let text = state.compactName ?? ""
        ViewThatFits(in: .horizontal) {
            Text(text).fixedSize()
            Text(String(text.prefix(2))).fixedSize()
            Text(String(text.prefix(1)))
        }
        .font(.system(size: 12, weight: .semibold))
        .foregroundStyle(.white)
        .lineLimit(1)
        .frame(maxWidth: 30, alignment: .leading)
    }
}

private extension ClassIslandActivityComponent {
    var hasScheduleDetailRow: Bool {
        kind == "schedule" && !text.isEmpty && !secondaryText.isEmpty && !extraText.isEmpty
    }
}

private extension ClassIslandActivityAttributes.ContentState {
    var expandedRows: [[ClassIslandActivityComponent]] {
        var rows: [[ClassIslandActivityComponent]] = []
        var hasCourseTimer = false
        let supportedKinds = ["schedule", "date", "clock", "weather", "countdown", "text", "separator"]
        for component in (components ?? []).prefix(6) where supportedKinds.contains(component.kind) {
            if component.kind == "countdown" && component.targetTime == nil {
                guard timerRange != nil, !hasCourseTimer else { continue }
                hasCourseTimer = true
            }
            if !isFullWidth(component), let last = rows.last, last.count == 1,
               let previous = last.first, !isFullWidth(previous) {
                rows[rows.count - 1].append(component)
            } else {
                rows.append([component])
            }
        }

        // 先确定实际可见的行，再决定标题和倒计时是否需要在顶部补齐。
        var usedHeight: CGFloat = 0
        return rows.prefix { row in
            let rowHeight = row.map(estimatedHeight).max() ?? 0
            let nextHeight = usedHeight + (usedHeight > 0 ? 4 : 0) + rowHeight
            guard nextHeight <= 86 else { return false }
            usedHeight = nextHeight
            return true
        }.map { $0 }
    }

    func isFullWidth(_ component: ClassIslandActivityComponent) -> Bool {
        ["schedule", "text"].contains(component.kind)
    }

    func estimatedHeight(_ component: ClassIslandActivityComponent) -> CGFloat {
        switch component.kind {
        case "separator": return 14
        case "schedule":
            return 18 + (component.hasScheduleDetailRow ? 16 : 0)
                + (component.showProgress && progressRange != nil ? 7 : 0)
        default: return 16
        }
    }
}

private struct ClassIslandExpandedComponents: View {
    let rows: [[ClassIslandActivityComponent]]
    let state: ClassIslandActivityAttributes.ContentState

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            ForEach(Array(rows.enumerated()), id: \.offset) { _, row in
                HStack(alignment: .center, spacing: 12) {
                    ForEach(Array(row.enumerated()), id: \.offset) { _, component in
                        componentView(component)
                            .frame(maxWidth: .infinity, alignment: .leading)
                    }
                }
            }
        }
    }

    @ViewBuilder
    private func componentView(_ component: ClassIslandActivityComponent) -> some View {
        switch component.kind {
        case "separator":
            Rectangle().fill(Color.white.opacity(0.16)).frame(width: 1, height: 14)
        case "schedule":
            VStack(alignment: .leading, spacing: 1) {
                HStack(spacing: 6) {
                    componentIcon(component)
                    if !component.text.isEmpty {
                        Text(component.text).font(.system(size: 15, weight: .semibold))
                            .layoutPriority(1)
                    }
                    if !component.secondaryText.isEmpty && !component.hasScheduleDetailRow {
                        Text(component.secondaryText).foregroundStyle(activitySecondary)
                    }
                    if !component.extraText.isEmpty {
                        Spacer(minLength: 4)
                        Text(component.extraText).foregroundStyle(activitySecondary)
                    }
                }
                .font(.system(size: 12, weight: .medium)).lineLimit(1)
                if component.hasScheduleDetailRow {
                    Text(component.secondaryText)
                        .font(.system(size: 12, weight: .medium)).foregroundStyle(activitySecondary)
                        .lineLimit(1).padding(.leading, 22)
                }
                if component.showProgress {
                    ClassIslandProgressView(state: state)
                }
            }
        case "countdown":
            HStack(spacing: 6) {
                componentIcon(component)
                Text(component.targetTime == nil ? state.timerLabel : component.text)
                    .font(.system(size: 12, weight: .medium)).foregroundStyle(activitySecondary).lineLimit(1)
                countdownValue(component)
                    .font(.system(size: 13, weight: .semibold, design: .rounded))
                    .foregroundStyle(activityAccent).layoutPriority(1)
            }
        case "clock":
            HStack(spacing: 6) {
                componentIcon(component)
                if let targetTime = component.targetTime {
                    let start = Date(timeIntervalSince1970: targetTime)
                    let end = Calendar.current.date(byAdding: .day, value: 1, to: start) ?? start.addingTimeInterval(86400)
                    Text(timerInterval: start...end, countsDown: false, showsHours: true)
                        .font(.system(size: 11)).monospacedDigit().lineLimit(1).minimumScaleFactor(0.75)
                        .multilineTextAlignment(.leading)
                } else {
                    Text(component.text).font(.system(size: 11)).monospacedDigit().lineLimit(1)
                }
            }
        case "date", "weather", "text":
            HStack(spacing: 6) {
                componentIcon(component)
                Text(component.text).font(.system(size: 12, weight: .medium)).lineLimit(1)
                if !component.secondaryText.isEmpty {
                    Text(component.secondaryText)
                        .font(.system(size: 11)).foregroundStyle(activitySecondary).lineLimit(1)
                }
            }
        default:
            EmptyView()
        }
    }

    @ViewBuilder
    private func countdownValue(_ component: ClassIslandActivityComponent) -> some View {
        if let targetTime = component.targetTime {
            let targetDate = Date(timeIntervalSince1970: targetTime)
            let now = Date()
            if targetDate > now {
                Text(timerInterval: now...targetDate,
                     countsDown: true, showsHours: true)
                    .monospacedDigit().lineLimit(1).minimumScaleFactor(0.85)
                    .multilineTextAlignment(.leading)
            } else {
                Text("已到日期")
            }
        } else if let range = state.timerRange {
            Text(timerInterval: range, countsDown: true, showsHours: false)
                .monospacedDigit().lineLimit(1).minimumScaleFactor(0.85)
                .multilineTextAlignment(.leading)
        }
    }

    @ViewBuilder
    private func componentIcon(_ component: ClassIslandActivityComponent) -> some View {
        if !component.symbolName.isEmpty {
            Image(systemName: component.symbolName)
                .font(.system(size: 12))
                .foregroundStyle(activityAccent)
                .frame(width: 16)
        }
    }
}

struct ClassIslandLockScreenView: View {
    let state: ClassIslandActivityAttributes.ContentState
    let isStale: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: ActivityLayout.rowSpacing) {
            HStack(spacing: 7) {
                ClassIslandBrandIcon(size: 19)
                ClassIslandPhaseLabel(state: state, isStale: isStale)
                Spacer(minLength: 4)
                if !isStale, let interval = state.intervalLabel {
                    Text(interval).font(.caption.monospacedDigit()).foregroundStyle(activitySecondary)
                }
            }
            if isStale {
                ClassIslandStaleNotice(state: state)
            } else {
                ClassIslandLessonSummary(state: state, onLockScreen: true)
            }
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 12)
        .foregroundStyle(.white)
    }
}

private struct ClassIslandPhaseLabel: View {
    let state: ClassIslandActivityAttributes.ContentState
    let isStale: Bool

    var body: some View {
        HStack(spacing: 5) {
            if isStale {
                Image(systemName: "exclamationmark.triangle.fill")
            } else if state.phase == .onClass {
                Circle().frame(width: 6, height: 6)
            } else {
                Image(systemName: state.phase.symbolName)
            }
            Text(isStale ? "待更新" : state.phase.displayName)
        }
        .font(.system(size: 13, weight: .semibold))
        .foregroundStyle(isStale ? Color.orange : activityAccent)
        .lineLimit(1)
    }
}

private struct ClassIslandLessonTitle: View {
    let name: String

    var body: some View {
        Text(name)
            .font(.system(size: 21, weight: .semibold))
            .lineLimit(1).minimumScaleFactor(0.8)
    }
}

private struct ClassIslandLessonSummary: View {
    let state: ClassIslandActivityAttributes.ContentState
    let onLockScreen: Bool

    var body: some View {
        VStack(alignment: .leading, spacing: ActivityLayout.rowSpacing) {
            if onLockScreen && (state.subjectName != nil || state.displayedLocation != nil || state.timerRange != nil) {
                HStack(spacing: 10) {
                    VStack(alignment: .leading, spacing: 3) {
                        if let name = state.subjectName {
                            ClassIslandLessonTitle(name: name)
                        }
                        location
                    }
                    Spacer(minLength: 0)
                    if let range = state.timerRange {
                        ClassIslandTimer(state: state, range: range, compact: false)
                            .layoutPriority(1)
                    }
                }
            } else if !onLockScreen && (state.subjectName != nil || state.displayedLocation != nil) {
                HStack(spacing: 10) {
                    if let name = state.subjectName {
                        ClassIslandLessonTitle(name: name)
                    }
                    Spacer(minLength: 0)
                    location
                }
            }
            if !state.displayedTimeText.isEmpty || state.displayedTeacherName != nil {
                HStack(spacing: 10) {
                    if !state.displayedTimeText.isEmpty {
                        Label(state.displayedTimeText, systemImage: "clock")
                            .monospacedDigit().layoutPriority(1)
                    }
                    if let teacher = state.displayedTeacherName {
                        Spacer(minLength: 0)
                        Label(teacher, systemImage: "person")
                    }
                }
                .font(.system(size: 12, weight: .medium)).foregroundStyle(activitySecondary)
                .lineLimit(1)
            }
            if state.phase == .onClass {
                ClassIslandProgressView(state: state)
            }
        }
    }

    @ViewBuilder
    private var location: some View {
        if let location = state.displayedLocation {
            Label(location, systemImage: "mappin.and.ellipse")
                .font(.system(size: 14, weight: .medium)).foregroundStyle(activitySecondary)
                .lineLimit(1).minimumScaleFactor(0.85)
        }
    }
}

private struct ClassIslandTimer: View {
    let state: ClassIslandActivityAttributes.ContentState
    let range: ClosedRange<Date>
    let compact: Bool

    var body: some View {
        VStack(alignment: .trailing, spacing: 0) {
            Text(state.timerLabel)
                .font(.system(size: 12, weight: .medium)).foregroundStyle(activitySecondary)
            ClassIslandTimerDigits(range: range)
                .font(.system(size: compact ? 19 : 27, weight: .semibold, design: .rounded))
                .frame(width: compact ? 76 : 110, alignment: .trailing)
        }
        .accessibilityElement(children: .combine)
    }
}

private struct ClassIslandTimerDigits: View {
    let range: ClosedRange<Date>

    var body: some View {
        // 系统倒计时会占满提议宽度，由各展示区域限制宽度。
        Text(timerInterval: range, countsDown: true, showsHours: false)
            .foregroundStyle(activityAccent).monospacedDigit().multilineTextAlignment(.trailing)
            .lineLimit(1).minimumScaleFactor(0.75)
    }
}

private struct ClassIslandBrandIcon: View {
    let size: CGFloat
    private static let image = Bundle.main.url(forResource: "ClassIslandBrand", withExtension: "png")
        .flatMap { UIImage(contentsOfFile: $0.path) }
    var body: some View {
        if let image = Self.image {
            Image(uiImage: image).resizable().scaledToFit().frame(width: size, height: size).accessibilityHidden(true)
        } else {
            Image(systemName: "book.closed.fill")
                .resizable().scaledToFit().foregroundStyle(activityAccent)
                .frame(width: size, height: size).accessibilityHidden(true)
        }
    }
}

private struct ClassIslandLessonIcon: View {
    let encodedImage: String?
    let size: CGFloat
    var body: some View {
        Group {
            if let encodedImage, let data = Data(base64Encoded: encodedImage), let image = UIImage(data: data) {
                Image(uiImage: image).resizable().scaledToFit()
            } else {
                Image(systemName: "book.closed.fill").resizable().scaledToFit().foregroundStyle(activityAccent)
            }
        }
        .frame(width: size, height: size).accessibilityHidden(true)
    }
}

private struct ClassIslandStaleNotice: View {
    let state: ClassIslandActivityAttributes.ContentState

    var body: some View {
        VStack(alignment: .leading, spacing: 4) {
            if let name = state.subjectName {
                Text("上次记录 · \(name)").font(.headline).lineLimit(1)
            }
            Text("打开 ClassIsland 更新课表")
                .font(.subheadline).foregroundStyle(activitySecondary)
        }
    }
}

private struct ClassIslandProgressView: View {
    let state: ClassIslandActivityAttributes.ContentState
    var body: some View {
        if let range = state.progressRange {
            // 系统刷新 C# 提供的时间区间，扩展不自行推进课程状态。
            // 显式移除默认的已过时长，避免文字溢出进度条的固定高度。
            ProgressView(timerInterval: range, countsDown: false) {
                EmptyView()
            } currentValueLabel: {
                EmptyView()
            }
            .tint(activityAccent)
            .scaleEffect(x: 1, y: 1.5).frame(height: 6)
        }
    }
}

private extension ClassIslandActivityPhase {
    var displayName: String {
        switch self {
        case .none: return "即将上课"
        case .onClass: return "正在上课"
        case .breaking: return "课间休息"
        case .afterSchool: return "已放学"
        }
    }
    var symbolName: String {
        switch self {
        case .none: return "clock"
        case .onClass: return "book.closed.fill"
        case .breaking: return "cup.and.saucer.fill"
        case .afterSchool: return "house.fill"
        }
    }
}

private extension ClassIslandActivityAttributes.ContentState {
    var subjectName: String? {
        guard displayOptions?.showSubjectName != false else { return nil }
        if phase == .breaking && details == nil { return nil }
        let name = details?.lessonName ?? (compactText.isEmpty ? title : compactText)
        return name.isEmpty ? nil : name
    }
    var compactName: String? {
        guard displayOptions?.showSubjectName != false else { return nil }
        if phase == .breaking && details == nil { return "休" }
        return compactText.isEmpty ? subjectName : compactText
    }
    var accessibleTitle: String {
        subjectName.map { "\(phase.displayName)，\($0)" } ?? phase.displayName
    }
    var timerLabel: String {
        if phase == .onClass { return "距下课" }
        if phase == .breaking && details == nil { return "课间剩余" }
        return "距上课"
    }
    var timerRange: ClosedRange<Date>? {
        displayOptions?.showRemainingTime == false ? nil : progressRange
    }
    var displayedLocation: String? {
        guard displayOptions?.showLocation != false, let location = details?.location, !location.isEmpty else { return nil }
        return location
    }
    var displayedTeacherName: String? {
        guard displayOptions?.showTeacherName != false, let teacherName = details?.teacherName, !teacherName.isEmpty else { return nil }
        return teacherName
    }
    var displayedTimeText: String {
        displayOptions?.showTimeRange == false ? "" : (details?.timeText ?? detail)
    }
    var intervalLabel: String? {
        guard displayOptions?.showTimeRange != false, let details, !details.intervalTimeText.isEmpty else { return nil }
        return details.intervalTimeText
    }
    var progressRange: ClosedRange<Date>? {
        guard let startTime, let endTime, endTime > startTime else { return nil }
        return startTime...endTime
    }
    var deepLinkURL: URL? { URL(string: deepLink) }
}

private extension ActivityViewContext where Attributes == ClassIslandActivityAttributes {
    var classIslandIsStale: Bool {
        let hasPassedEndTime = state.endTime.map { Date() >= $0 } ?? false
        if #available(iOS 16.2, *) { return isStale || hasPassedEndTime }
        return hasPassedEndTime
    }
}

#if DEBUG
struct ClassIslandLiveActivityPreviews: PreviewProvider {
    static var previews: some View {
        VStack(spacing: 20) {
            ClassIslandLockScreenView(state: fixture(.onClass), isStale: false)
            ClassIslandLockScreenView(state: fixture(.breaking), isStale: false)
            ClassIslandLockScreenView(state: fixture(.onClass), isStale: true)
            ClassIslandLockScreenView(state: fixture(.breaking, full: true), isStale: false)
            let custom = fixture(.onClass, full: true)
            ClassIslandExpandedComponents(rows: custom.expandedRows, state: custom)
                .foregroundStyle(.white).padding(8)
        }
        .frame(width: 380).background(Color.black).previewLayout(.sizeThatFits)
    }
    static let components: [ClassIslandActivityComponent] = [
        .init(kind: "schedule", text: "高等数学", secondaryText: "A301 · 14:10–14:55",
              symbolName: "book.closed.fill", extraText: "下一节：物理 · 15:10–15:55"),
        .init(kind: "date", text: "10月11日 星期日", symbolName: "calendar"),
        .init(kind: "weather", text: "24 ℃", secondaryText: "多云", symbolName: "cloud.sun.fill"),
        .init(kind: "countdown", text: "课程剩余", symbolName: "hourglass"),
        .init(kind: "countdown", text: "期末考试", symbolName: "calendar.badge.clock",
              targetTime: Date().addingTimeInterval(86400 * 20).timeIntervalSince1970),
        .init(kind: "text", text: "认真学习，按时休息", symbolName: "text.alignleft")
    ]
    static func fixture(_ phase: ClassIslandActivityPhase, full: Bool = false) -> ClassIslandActivityAttributes.ContentState {
        let onClass = phase == .onClass
        let name = onClass ? "高等数学" : "物理"
        let time = onClass ? "14:10–14:55" : "15:10–15:55"
        return .init(
            phase: phase, title: name, subtitle: "", detail: time, compactText: onClass ? "高数" : "物",
            startTime: Date().addingTimeInterval(onClass ? -1800 : -900),
            endTime: Date().addingTimeInterval(onClass ? 900 : 300),
            deepLink: "classisland://app/live-activity",
            details: .init(lessonName: name, location: "A301", timeText: time,
                           intervalTimeText: onClass ? "" : "14:55–15:10", teacherName: "张老师"),
            components: full ? components : nil,
            displayOptions: .init(showTimeRange: full, showLocation: !onClass || full, showTeacherName: full))
    }
}
#endif
