import { COLLEGE_PROFILE_BY_CODE } from '../collegeProfiles';
import { V2_ENTITY_EXPERIENCES } from '../entityExperiences';
import { FacultyAlliedMedicalWorkspace } from '../colleges/FacultyAlliedMedicalWorkspace';
import { FacultyArtDesignWorkspace } from '../colleges/FacultyArtDesignWorkspace';
import { FacultyArtsWorkspace } from '../colleges/FacultyArtsWorkspace';
import { FacultyDentistryWorkspace } from '../colleges/FacultyDentistryWorkspace';
import { FacultyEconomicsAdminWorkspace } from '../colleges/FacultyEconomicsAdminWorkspace';
import { FacultyEducationWorkspace } from '../colleges/FacultyEducationWorkspace';
import { FacultyGraduateStudiesWorkspace } from '../colleges/FacultyGraduateStudiesWorkspace';
import { FacultyInformationTechnologyWorkspace } from '../colleges/FacultyInformationTechnologyWorkspace';
import { FacultyLawWorkspace } from '../colleges/FacultyLawWorkspace';
import { FacultyMediaWorkspace } from '../colleges/FacultyMediaWorkspace';
import { FacultyNursingWorkspace } from '../colleges/FacultyNursingWorkspace';
import { FacultyPharmacyWorkspace } from '../colleges/FacultyPharmacyWorkspace';
import { FacultyScienceWorkspace } from '../colleges/FacultyScienceWorkspace';
import { FacultyShariaWorkspace } from '../colleges/FacultyShariaWorkspace';
import { FacultyTechnicalCollegeWorkspace } from '../colleges/FacultyTechnicalCollegeWorkspace';
import { FacultyTechnologyEngineeringWorkspace } from '../colleges/FacultyTechnologyEngineeringWorkspace';
import { AdmissionsRegistrationWorkspace } from '../units/AdmissionsRegistrationWorkspace';
import { ComputerCenterWorkspace } from '../units/ComputerCenterWorkspace';
import { HealthCenterWorkspace } from '../units/HealthCenterWorkspace';
import { LibraryWorkspace } from '../units/LibraryWorkspace';
import { PresidencyDiwanWorkspace } from '../units/PresidencyDiwanWorkspace';
import { ProcurementWorkspace } from '../units/ProcurementWorkspace';
import { ScientificResearchWorkspace } from '../units/ScientificResearchWorkspace';
import type { EntityWorkspaceDefinition } from './entityWorkspaceTypes';

export const STRUCTURAL_UNIT_CODES = new Set<string>(['ROOT', 'ACADEMIC_AFFAIRS']);

export const ENTITY_WORKSPACE_REGISTRY: Record<string, EntityWorkspaceDefinition> = {
  // 16 Independent College Workspaces
  FAC_SHARIA: {
    unitCode: 'FAC_SHARIA',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-sharia',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_SHARIA.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_SHARIA.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_SHARIA,
    component: FacultyShariaWorkspace
  },
  FAC_ARTS: {
    unitCode: 'FAC_ARTS',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-arts',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_ARTS.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_ARTS.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_ARTS,
    component: FacultyArtsWorkspace
  },
  FAC_ECON_ADMIN: {
    unitCode: 'FAC_ECON_ADMIN',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-econ-admin',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_ECON_ADMIN.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_ECON_ADMIN.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_ECON_ADMIN,
    component: FacultyEconomicsAdminWorkspace
  },
  FAC_EDU: {
    unitCode: 'FAC_EDU',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-edu',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_EDU.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_EDU.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_EDU,
    component: FacultyEducationWorkspace
  },
  FAC_LAW: {
    unitCode: 'FAC_LAW',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-law',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_LAW.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_LAW.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_LAW,
    component: FacultyLawWorkspace
  },
  FAC_ARTS_DESIGN: {
    unitCode: 'FAC_ARTS_DESIGN',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-arts-design',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_ARTS_DESIGN.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_ARTS_DESIGN.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_ARTS_DESIGN,
    component: FacultyArtDesignWorkspace
  },
  FAC_MEDIA: {
    unitCode: 'FAC_MEDIA',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-media',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_MEDIA.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_MEDIA.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_MEDIA,
    component: FacultyMediaWorkspace
  },
  FAC_DENTISTRY: {
    unitCode: 'FAC_DENTISTRY',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-dentistry',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_DENTISTRY.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_DENTISTRY.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_DENTISTRY,
    component: FacultyDentistryWorkspace
  },
  FAC_PHARMACY: {
    unitCode: 'FAC_PHARMACY',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-pharmacy',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_PHARMACY.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_PHARMACY.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_PHARMACY,
    component: FacultyPharmacyWorkspace
  },
  FAC_NURSING: {
    unitCode: 'FAC_NURSING',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-nursing',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_NURSING.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_NURSING.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_NURSING,
    component: FacultyNursingWorkspace
  },
  FAC_ALLIED_MEDICAL: {
    unitCode: 'FAC_ALLIED_MEDICAL',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-allied-medical',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_ALLIED_MEDICAL.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_ALLIED_MEDICAL.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_ALLIED_MEDICAL,
    component: FacultyAlliedMedicalWorkspace
  },
  FAC_SCIENCE: {
    unitCode: 'FAC_SCIENCE',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-science',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_SCIENCE.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_SCIENCE.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_SCIENCE,
    component: FacultyScienceWorkspace
  },
  FAC_IT: {
    unitCode: 'FAC_IT',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-it',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_IT.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_IT.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_IT,
    component: FacultyInformationTechnologyWorkspace
  },
  FAC_TECH_ENG: {
    unitCode: 'FAC_TECH_ENG',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-tech-eng',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_TECH_ENG.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_TECH_ENG.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_TECH_ENG,
    component: FacultyTechnologyEngineeringWorkspace
  },
  FAC_GRADUATE_STUDIES: {
    unitCode: 'FAC_GRADUATE_STUDIES',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-graduate-studies',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_GRADUATE_STUDIES.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_GRADUATE_STUDIES.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_GRADUATE_STUDIES,
    component: FacultyGraduateStudiesWorkspace
  },
  FAC_TECHNICAL_COLLEGE: {
    unitCode: 'FAC_TECHNICAL_COLLEGE',
    experienceCode: 'COLLEGES',
    category: 'College',
    routeSlug: 'colleges/fac-technical-college',
    titleAr: COLLEGE_PROFILE_BY_CODE.FAC_TECHNICAL_COLLEGE.officialNameAr,
    titleEn: COLLEGE_PROFILE_BY_CODE.FAC_TECHNICAL_COLLEGE.officialNameEn,
    profile: V2_ENTITY_EXPERIENCES.COLLEGES,
    collegeProfile: COLLEGE_PROFILE_BY_CODE.FAC_TECHNICAL_COLLEGE,
    component: FacultyTechnicalCollegeWorkspace
  },

  // 7 Administrative and Service Entity Workspaces
  HEALTH_CENTER: {
    unitCode: 'HEALTH_CENTER',
    experienceCode: 'HEALTH_CENTER',
    category: 'AdminService',
    routeSlug: 'units/health-center',
    titleAr: V2_ENTITY_EXPERIENCES.HEALTH_CENTER.defaultNameAr,
    titleEn: V2_ENTITY_EXPERIENCES.HEALTH_CENTER.defaultNameEn,
    profile: V2_ENTITY_EXPERIENCES.HEALTH_CENTER,
    component: HealthCenterWorkspace
  },
  LIBRARY: {
    unitCode: 'LIBRARY',
    experienceCode: 'LIBRARY',
    category: 'AdminService',
    routeSlug: 'units/library',
    titleAr: V2_ENTITY_EXPERIENCES.LIBRARY.defaultNameAr,
    titleEn: V2_ENTITY_EXPERIENCES.LIBRARY.defaultNameEn,
    profile: V2_ENTITY_EXPERIENCES.LIBRARY,
    component: LibraryWorkspace
  },
  COMPUTER_CENTER: {
    unitCode: 'COMPUTER_CENTER',
    experienceCode: 'COMPUTER_CENTER',
    category: 'AdminService',
    routeSlug: 'units/computer-center',
    titleAr: V2_ENTITY_EXPERIENCES.COMPUTER_CENTER.defaultNameAr,
    titleEn: V2_ENTITY_EXPERIENCES.COMPUTER_CENTER.defaultNameEn,
    profile: V2_ENTITY_EXPERIENCES.COMPUTER_CENTER,
    component: ComputerCenterWorkspace
  },
  ADMISSIONS_REGISTRATION: {
    unitCode: 'ADMISSIONS_REGISTRATION',
    experienceCode: 'ADMISSIONS_REGISTRATION',
    category: 'AdminService',
    routeSlug: 'units/admissions-registration',
    titleAr: V2_ENTITY_EXPERIENCES.ADMISSIONS_REGISTRATION.defaultNameAr,
    titleEn: V2_ENTITY_EXPERIENCES.ADMISSIONS_REGISTRATION.defaultNameEn,
    profile: V2_ENTITY_EXPERIENCES.ADMISSIONS_REGISTRATION,
    component: AdmissionsRegistrationWorkspace
  },
  PROCUREMENT: {
    unitCode: 'PROCUREMENT',
    experienceCode: 'PROCUREMENT',
    category: 'AdminService',
    routeSlug: 'units/procurement',
    titleAr: V2_ENTITY_EXPERIENCES.PROCUREMENT.defaultNameAr,
    titleEn: V2_ENTITY_EXPERIENCES.PROCUREMENT.defaultNameEn,
    profile: V2_ENTITY_EXPERIENCES.PROCUREMENT,
    component: ProcurementWorkspace
  },
  SCIENTIFIC_RESEARCH: {
    unitCode: 'SCIENTIFIC_RESEARCH',
    experienceCode: 'SCIENTIFIC_RESEARCH',
    category: 'AdminService',
    routeSlug: 'units/scientific-research',
    titleAr: V2_ENTITY_EXPERIENCES.SCIENTIFIC_RESEARCH.defaultNameAr,
    titleEn: V2_ENTITY_EXPERIENCES.SCIENTIFIC_RESEARCH.defaultNameEn,
    profile: V2_ENTITY_EXPERIENCES.SCIENTIFIC_RESEARCH,
    component: ScientificResearchWorkspace
  },
  PRESIDENCY_DIWAN: {
    unitCode: 'PRESIDENCY_DIWAN',
    experienceCode: 'PRESIDENCY_DIWAN',
    category: 'AdminService',
    routeSlug: 'units/presidency-diwan',
    titleAr: V2_ENTITY_EXPERIENCES.PRESIDENCY_DIWAN.defaultNameAr,
    titleEn: V2_ENTITY_EXPERIENCES.PRESIDENCY_DIWAN.defaultNameEn,
    profile: V2_ENTITY_EXPERIENCES.PRESIDENCY_DIWAN,
    component: PresidencyDiwanWorkspace
  }
};

export const ALL_REGISTERED_UNIT_CODES = Object.keys(ENTITY_WORKSPACE_REGISTRY);
