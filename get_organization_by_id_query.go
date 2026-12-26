package organizations

import (
	"context"
	"errors"
	"strings"
	"testing"
)

// GET /api/v1/organizations/{id}

type GetOrganizationByIDQuery struct {
	ID OrganizationID `route:"id"`
}

type GetOrganizationByIDOutcome = Outcome[
	OrganizationViewModel,
	OneOf3[OrganizationNotFound, InvalidRequest, DatabaseReadFailed],
]

var GetOrganizationByIDEndpoint api.Endpoint = api.
	Get(Routes.Organizations.Item, getOrganizationByID).
	Summary("Get organization by ID").
	RequireAuthorization().
	Validate(func(q *GetOrganizationByIDQuery, rules *Rules) {
		rules.For(&q.ID).NotEmpty()
	}).
	Promises(func(it *RequestPromises) {
		it.About(Organization{}).
			SeenBy(ItsMembers | SystemAdmins).
			OthersGet(OrganizationNotFound{}).
			SentBy(ItsMembers | SystemAdmins).
			Reads()
	})

func getOrganizationByID(
	ctx context.Context,
	q GetOrganizationByIDQuery,
	access CurrentUserAccess,
) GetOrganizationByIDOutcome {
	org := OrganizationFields

	return model.Query[Organization]().
		Scope(access.VisibleOrganizations).
		Where(org.ID.Eq(q.ID)).
		With(org.Addresses).
		Project(OrganizationViewModelProjection).
		FirstOrError(ctx, OrganizationNotFound{ID: q.ID})
}

// GET /api/v1/organizations?status=Active&q=acme&sort=-createdAt&limit=20

type ListOrganizationsQuery struct {
	Status string `query:"status"`
	Search string `query:"q"`
	Sort   string `query:"sort" default:"name"`
	Cursor string `query:"cursor"`
	Limit  int    `query:"limit" default:"20"`
}

type ListOrganizationsOutcome = Outcome[
	Page[OrganizationViewModel],
	OneOf3[InvalidRequest, InvalidCursor, DatabaseReadFailed],
]

var organizationSorts = paging.Sorts[Organization]().
	Default("name", OrganizationFields.Name).
	Allow("createdAt", OrganizationFields.CreatedOn).
	BreakTiesWith(OrganizationFields.ID)

var ListOrganizationsEndpoint api.Endpoint = api.
	Get(Routes.Organizations.Collection, listOrganizations).
	Summary("List organizations").
	RequireAuthorization().
	Feature(FeatureKeys.Organizations.GetList).
	Validate(func(q *ListOrganizationsQuery, rules *Rules) {
		rules.For(&q.Status).WhenPresent().OneOf(OrganizationStatuses)
		rules.For(&q.Sort).SortKey(organizationSorts)
		rules.For(&q.Limit).AtLeast(1)
	}).
	Promises(func(it *RequestPromises) {
		it.SentBy(SignedIn).Lists(Organization{}, ItsMembers|SystemAdmins)
	})

func listOrganizations(ctx context.Context, q ListOrganizationsQuery, access CurrentUserAccess) ListOrganizationsOutcome {
	org := OrganizationFields
	search := strings.TrimSpace(q.Search)

	return model.Query[Organization]().
		Scope(access.VisibleOrganizations).
		WhereIf(q.Status != "", org.Status.Eq(q.Status)).
		WhereIf(search != "", org.Name.ContainsIgnoreCase(search)).
		OrderBy(organizationSorts.Resolve(q.Sort)).
		With(org.Addresses).
		Project(OrganizationViewModelProjection).
		CursorPaginate(ctx, q.Cursor, min(q.Limit, paging.MaxLimit))
}

// GET /api/v1/organizations/{organizationId}/workload?days=7&overdueOnly=true

type OrganizationWorkloadQuery struct {
	OrganizationID OrganizationID `route:"organizationId"`
	Days           int            `query:"days" default:"7"`
	OverdueOnly    bool           `query:"overdueOnly"`
}

type OrganizationWorkloadOutcome = Outcome[
	Page[MemberWorkload],
	OneOf4[OrganizationNotFound, Forbidden, InvalidRequest, DatabaseReadFailed],
]

var OrganizationWorkloadEndpoint api.Endpoint = api.
	Get(Routes.Organizations.Workload, organizationWorkload).
	Summary("See how busy each member is").
	RequireAuthorization().
	Feature(FeatureKeys.Organizations.GetWorkload).
	Validate(func(q *OrganizationWorkloadQuery, rules *Rules) {
		rules.For(&q.OrganizationID).NotEmpty()
		rules.For(&q.Days).Between(1, 90)
	}).
	Promises(func(it *RequestPromises) {
		it.About(Organization{}).
			SeenBy(ItsMembers | SystemAdmins).
			OthersGet(OrganizationNotFound{}).
			SentBy(ItsAdmins | SystemAdmins).
			Reads()
	})

func organizationWorkload(
	ctx context.Context,
	q OrganizationWorkloadQuery,
	access CurrentUserAccess,
	clock Clock,
) OrganizationWorkloadOutcome {
	if err := access.RequireVisibleAdmin(ctx, q.OrganizationID); err != nil {
		return Failure(err)
	}

	now := clock.Now().UTC()
	since := now.AddDate(0, 0, -q.Days)
	todo, member := TodoFields, OrganizationUserFields
	open := todo.IsCompleted.IsFalse()
	overdue := open.And(todo.DueDate.Before(DateOf(now)))
	recent := todo.IsCompleted.IsTrue().And(todo.CompletedOn.AtLeast(since))

	counts := model.Query[Todo]().
		Where(todo.OrganizationID.Eq(q.OrganizationID)).
		Where(open.Or(recent)).
		GroupBy(todo.CreatedByID).
		Select(
			todo.CreatedByID.As("userID"),
			CountIf(open).As("openCount"),
			CountIf(overdue).As("overdueCount"),
			CountIf(recent).As("completedCount"),
			MinIf(open, todo.DueDate).As("nextDueDate"),
		).AsSubquery("counts")

	return model.Query[OrganizationUser]().
		Where(member.OrganizationID.Eq(q.OrganizationID)).
		Where(member.Status.Eq(Active)).
		Join(member.User).
		LeftJoinSub(counts, counts.UserID.Eq(member.UserID)).
		WhereIf(q.OverdueOnly, counts.OverdueCount.Gt(0)).
		Select(
			member.UserID, member.User.FirstName, member.User.LastName,
			counts.OpenCount.OrZero().As("openCount"),
			counts.OverdueCount.OrZero().As("overdueCount"),
			counts.CompletedCount.OrZero().As("completedCount"),
			counts.NextDueDate,
		).
		OrderByDesc(counts.OverdueCount.OrZero()).
		ThenByDesc(counts.OpenCount.OrZero()).
		ThenBy(member.User.LastName).
		ThenBy(member.ID).
		AllAsPage[MemberWorkload](ctx)
}

// Proposed PATCH /api/v1/organizations/{id}

type PatchOrganizationCommand struct {
	ID          OrganizationID               `route:"id"`
	Version     Version                      `header:"If-Match"`
	Description validation.Sometimes[string] `json:"description"`
	WebsiteURL  validation.Sometimes[string] `json:"websiteUrl"`
}

type PatchOrganizationOutcome = Outcome[
	OrganizationViewModel,
	OneOf6[OrganizationNotFound, Forbidden, InvalidRequest, VersionConflict, DatabaseReadFailed, DatabaseWriteFailed],
]

var PatchOrganizationEndpoint api.Endpoint = api.
	Patch(Routes.Organizations.Item, patchOrganization).
	Summary("Update organization details").
	RequireAuthorization().
	Validate(func(q *PatchOrganizationCommand, rules *Rules) {
		rules.For(&q.ID).NotEmpty()
		rules.For(&q.Version).Required()
		rules.AtLeastOnePresent(&q.Description, &q.WebsiteURL)
		rules.For(&q.WebsiteURL).WhenPresent().Nullable().URL()
	}).
	Promises(func(it *RequestPromises) {
		it.About(Organization{}).
			SeenBy(ItsMembers|SystemAdmins).
			OthersGet(OrganizationNotFound{}).
			SentBy(ItsAdmins|SystemAdmins).
			Updates(OrganizationFields.Description, OrganizationFields.WebsiteURL)
	})

func patchOrganization(ctx context.Context, q PatchOrganizationCommand, access CurrentUserAccess) PatchOrganizationOutcome {
	return db.TransactionOutcome(ctx, func(tx context.Context) PatchOrganizationOutcome {
		if err := access.RequireVisibleAdmin(tx, q.ID); err != nil {
			return Failure(err)
		}

		org := OrganizationFields
		changes := db.Changes()
		if q.Description.Present() {
			changes.Set(org.Description, q.Description.ValueOrNull())
		}
		if q.WebsiteURL.Present() {
			changes.Set(org.WebsiteURL, q.WebsiteURL.ValueOrNull())
		}

		return model.Query[Organization]().
			Scope(access.VisibleOrganizations).
			Where(org.ID.Eq(q.ID)).
			ExpectVersion(q.Version, VersionConflict{}).
			UpdateAndReturn(tx, changes, OrganizationViewModelProjection)
	})
}

// Shared access and persistence examples

type CurrentUserAccess struct {
	UserID        UserID
	IsSystemAdmin bool
}

func (a CurrentUserAccess) VisibleOrganizations(orgs *model.Builder[Organization]) *model.Builder[Organization] {
	org := OrganizationFields
	orgs = orgs.WithoutFilter(Tenant).Where(org.IsDeleted.IsFalse())
	if a.IsSystemAdmin {
		return orgs
	}

	member := OrganizationUserFields
	mine := model.Query[OrganizationUser]().
		Where(member.UserID.Eq(a.UserID)).
		Where(member.Status.Eq(Active)).
		Where(member.IsDeleted.IsFalse()).
		Select(member.OrganizationID)

	return orgs.Where(org.Status.Ne(Suspended)).WhereIn(org.ID, mine)
}

func (a CurrentUserAccess) RequireVisibleAdmin(ctx context.Context, id OrganizationID) error {
	return request.Once(ctx, adminCheckKey{a.UserID, id}, func() error {
		org := OrganizationFields
		visible, err := model.Query[Organization]().
			Scope(a.VisibleOrganizations).
			Where(org.ID.Eq(id)).
			Exists(ctx)
		if err != nil {
			return classifyReadError(err)
		}
		if !visible {
			return OrganizationNotFound{ID: id}
		}
		if a.IsSystemAdmin {
			return nil
		}

		member := OrganizationUserFields
		admin, err := model.Query[OrganizationUser]().
			Where(member.OrganizationID.Eq(id)).
			Where(member.UserID.Eq(a.UserID)).
			Where(member.Status.Eq(Active)).
			Where(member.IsDeleted.IsFalse()).
			Where(member.IsAdmin.IsTrue()).
			Exists(ctx)
		if err != nil {
			return classifyReadError(err)
		}
		if !admin {
			return Forbidden{}
		}
		return nil
	})
}

type adminCheckKey struct {
	User         UserID
	Organization OrganizationID
}

func classifyReadError(err error) DatabaseReadFailed {
	return DatabaseReadFailed{Kind: db.FailureOf(err), Cause: err}
}

func firstOrError[T any](ctx context.Context, query *model.Builder[T], missing error) (T, error) {
	row, err := query.First(ctx)
	if err != nil {
		var zero T
		var absent *db.NotFoundError
		if errors.As(err, &absent) {
			return zero, missing
		}
		return zero, classifyReadError(err)
	}
	return row, nil
}

// Feature tests (organizations_test.go)

func TestGetOrganizationByID(t *testing.T) {
	app := test.New(t).FreshDatabase()
	acme := app.Factory.Organization().WithAddress().Create()
	member := app.Factory.User().MemberOf(acme).Create()
	outsider := app.Factory.User().Create()
	admin := app.Factory.User().SystemAdmin().Create()
	path := Routes.Organizations.Item.Bind("id", acme.ID)

	app.Client().ActingAs(member).Get(path).
		AssertOK().
		AssertJSON("id", acme.ID).
		AssertJSONCount("addresses", 1).
		AssertJSONMissing("version").
		AssertETag(acme.Version)

	app.Client().ActingAs(admin).Get(path).AssertOK()
	app.Client().ActingAs(outsider).Get(path).
		AssertNotFound().AssertProblem("organization.not_found")
	app.Client().Get(path).AssertUnauthorized()

	app.Client().ActingAs(member).
		WithHeader("If-None-Match", ETag(acme.Version)).
		Get(path).AssertNotModified().AssertEmptyBody()
}

func TestOrganizationScope(t *testing.T) {
	app := test.New(t).FreshDatabase()
	caller := app.Factory.User().Create()
	access := app.AccessFor(caller)

	sql, args, err := model.Query[Organization]().
		Scope(access.VisibleOrganizations).
		ToSQL(app.Context())
	require.NoError(t, err)
	require.Contains(t, sql, "organization_users")
	require.Contains(t, args, caller.ID)
}

// Compiled migration (database/migrations)

var addOrganizationListIndex = migration.Define("add_organization_list_index",
	func(ctx context.Context, schema *Schema) error {
		return schema.Table("organizations").
			Index("name", "id").
			Apply(ctx)
	},
)
